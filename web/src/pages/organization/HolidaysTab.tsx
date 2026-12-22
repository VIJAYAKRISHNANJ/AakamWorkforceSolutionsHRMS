import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { ChevronLeft, ChevronRight, Loader2, Pencil, Plus, Trash2 } from 'lucide-react'
import { orgApi, type Holiday, type HolidayType } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'

/** yyyy-mm-dd as a local date (new Date('yyyy-mm-dd') would be UTC and can show the day before) */
function parseDay(iso: string) {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(y, m - 1, d)
}

function HolidayForm(props: { holiday?: Holiday; onClose: () => void; onSaved: () => void }) {
  const { holiday } = props
  const [date, setDate] = useState(holiday?.date ?? '')
  const [name, setName] = useState(holiday?.name ?? '')
  const [type, setType] = useState<HolidayType>(holiday?.type ?? 'Public')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await orgApi.saveHoliday({ id: holiday?.id, date, name, type })
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={holiday ? 'Edit holiday' : 'Add holiday'}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="holiday-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            {holiday ? 'Save changes' : 'Add'}
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="holiday-form" onSubmit={submit} className="space-y-4">
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="h-date">
              Date
            </label>
            <input
              id="h-date"
              type="date"
              className={inputClass}
              value={date}
              onChange={(e) => setDate(e.target.value)}
              required
            />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="h-type">
              Type
            </label>
            <select id="h-type" className={inputClass} value={type} onChange={(e) => setType(e.target.value as HolidayType)}>
              <option value="Public">Public — office closed</option>
              <option value="Optional">Optional — staff may choose</option>
            </select>
          </div>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="h-name">
            Name
          </label>
          <input
            id="h-name"
            className={inputClass}
            value={name}
            onChange={(e) => setName(e.target.value)}
            placeholder="Republic Day"
            maxLength={100}
            required
          />
        </div>
      </form>
    </Modal>
  )
}

export function HolidaysTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('company.manage') ?? false
  const [year, setYear] = useState(() => new Date().getFullYear())
  const [items, setItems] = useState<Holiday[] | null>(null)
  const [editing, setEditing] = useState<Holiday | 'new' | null>(null)
  const [deleting, setDeleting] = useState<Holiday | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const [today] = useState(() => {
    const d = new Date()
    d.setHours(0, 0, 0, 0)
    return d
  })

  const load = useCallback(async () => {
    try {
      const list = await orgApi.holidays(year)
      setItems(list)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load holidays.')
    }
  }, [year])

  useEffect(() => {
    let live = true
    orgApi
      .holidays(year)
      .then((list) => live && (setItems(list), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load holidays.'))
    return () => {
      live = false
    }
  }, [year])

  async function remove(h: Holiday) {
    setBusy(true)
    setError(null)
    try {
      await orgApi.deleteHoliday(h.id)
      setDeleting(null)
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not delete.')
    } finally {
      setBusy(false)
    }
  }

  const publicCount = items?.filter((h) => h.type === 'Public').length ?? 0
  const optionalCount = (items?.length ?? 0) - publicCount

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <button className={secondaryButton + ' p-2'} onClick={() => setYear(year - 1)} aria-label="Previous year">
            <ChevronLeft className="size-4" />
          </button>
          <span className="w-16 text-center text-lg font-semibold">{year}</span>
          <button className={secondaryButton + ' p-2'} onClick={() => setYear(year + 1)} aria-label="Next year">
            <ChevronRight className="size-4" />
          </button>
          {items && items.length > 0 && (
            <span className="text-muted ml-2 text-sm">
              {publicCount} public · {optionalCount} optional
            </span>
          )}
        </div>
        {canManage && (
          <button className={primaryButton} onClick={() => setEditing('new')}>
            <Plus className="size-4" /> Add holiday
          </button>
        )}
      </div>

      <ErrorBanner message={error} />

      {!items ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading holidays…
        </div>
      ) : items.length === 0 ? (
        <EmptyState>
          No holidays for {year} yet.{canManage && ' Use “Add holiday” to build this year’s calendar.'}
        </EmptyState>
      ) : (
        <ul className="border-line divide-line divide-y overflow-hidden rounded-xl border bg-white">
          {items.map((h) => {
            const day = parseDay(h.date)
            const past = day < today
            return (
              <li key={h.id} className={'flex items-center gap-4 px-4 py-3 ' + (past ? 'opacity-60' : '')}>
                <div className="bg-brand-50 text-brand-700 flex size-12 shrink-0 flex-col items-center justify-center rounded-lg leading-none">
                  <span className="text-[10px] font-semibold uppercase">{day.toLocaleDateString('en-IN', { month: 'short' })}</span>
                  <span className="text-lg font-bold">{day.getDate()}</span>
                </div>
                <div className="min-w-0 flex-1">
                  <div className="font-medium">{h.name}</div>
                  <div className="text-muted text-xs">{day.toLocaleDateString('en-IN', { weekday: 'long' })}</div>
                </div>
                <Badge tone={h.type === 'Public' ? 'green' : 'amber'}>{h.type}</Badge>
                {canManage && (
                  <div className="flex shrink-0 gap-1">
                    <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setEditing(h)} aria-label={`Edit ${h.name}`}>
                      <Pencil className="size-4" />
                    </button>
                    <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setDeleting(h)} aria-label={`Delete ${h.name}`}>
                      <Trash2 className="size-4" />
                    </button>
                  </div>
                )}
              </li>
            )
          })}
        </ul>
      )}

      {editing && (
        <HolidayForm
          holiday={editing === 'new' ? undefined : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            load()
          }}
        />
      )}

      {deleting && (
        <Modal
          title="Delete holiday"
          onClose={() => setDeleting(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setDeleting(null)}>
                Cancel
              </button>
              <button className={primaryButton} onClick={() => remove(deleting)} disabled={busy}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Delete
              </button>
            </>
          }
        >
          <p className="text-sm">
            Remove <strong>{deleting.name}</strong> ({parseDay(deleting.date).toLocaleDateString('en-IN', { dateStyle: 'medium' })}) from the
            calendar?
          </p>
        </Modal>
      )}
    </div>
  )
}
