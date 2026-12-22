import { useEffect, useState, type FormEvent } from 'react'
import { Loader2, Pencil, Plus, X } from 'lucide-react'
import { leaveApi, type EmployeeBalances, type LeaveBalance, type LeaveRequest, type LeaveType } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { leaveSpan } from '../../lib/leave'
import { LeaveStatusBadge } from './leaveUi'

function YearPicker({ year, onChange }: { year: number; onChange: (y: number) => void }) {
  const [now] = useState(() => new Date().getFullYear())
  return (
    <div className="w-28">
      <select className={inputClass} value={year} onChange={(e) => onChange(Number(e.target.value))} aria-label="Year">
      {[now + 1, now, now - 1, now - 2].map((y) => (
        <option key={y}>{y}</option>
      ))}
      </select>
    </div>
  )
}

/** Every request for a year, with HR cancel. */
export function AllRequestsTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('leave.manage') ?? false
  const [year, setYear] = useState(() => new Date().getFullYear())
  const [status, setStatus] = useState('')
  const [items, setItems] = useState<LeaveRequest[] | null>(null)
  const [cancelling, setCancelling] = useState<LeaveRequest | null>(null)
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    leaveApi
      .all({ year, status: status || undefined })
      .then((r) => live && (setItems(r), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load requests.'))
    return () => {
      live = false
    }
  }, [year, status, version])

  async function cancel() {
    if (!cancelling) return
    setBusy(true)
    try {
      await leaveApi.cancel(cancelling.id, note)
      setCancelling(null)
      setVersion((v) => v + 1)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not cancel.')
      setCancelling(null)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div>
      <div className="mb-4 flex flex-wrap gap-2">
        <YearPicker year={year} onChange={setYear} />
        <select className={inputClass + ' sm:w-40'} value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status">
          <option value="">All statuses</option>
          <option value="Pending">Waiting</option>
          <option value="Approved">Approved</option>
          <option value="Rejected">Rejected</option>
          <option value="Cancelled">Cancelled</option>
        </select>
      </div>
      <ErrorBanner message={error} />
      {!items ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : items.length === 0 ? (
        <EmptyState>No leave requests match.</EmptyState>
      ) : (
        <ul className="border-line divide-line divide-y rounded-xl border bg-white">
          {items.map((r) => (
            <li key={r.id} className="flex flex-wrap items-start gap-3 px-4 py-3 text-sm">
              <div className="min-w-0 flex-1">
                <div className="font-medium">
                  {r.employeeName} <span className="text-muted text-xs font-normal">{r.employeeCode}</span>
                </div>
                <div>
                  {r.typeCode} · {leaveSpan(r)} · {r.days} day{r.days === 1 ? '' : 's'}
                </div>
                <div className="text-muted text-xs">{r.reason}</div>
                {r.decidedByName && (
                  <div className="text-muted text-xs">
                    by {r.decidedByName}
                    {r.decisionNote && `: “${r.decisionNote}”`}
                  </div>
                )}
              </div>
              <LeaveStatusBadge status={r.status} />
              {canManage && (r.status === 'Pending' || r.status === 'Approved') && (
                <button className={secondaryButton + ' px-2 py-1 text-xs'} onClick={() => (setNote(''), setCancelling(r))}>
                  <X className="size-3.5" /> Cancel
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {cancelling && (
        <Modal
          title="Cancel leave"
          onClose={() => setCancelling(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setCancelling(null)}>
                Keep it
              </button>
              <button className={primaryButton} onClick={cancel} disabled={busy}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Cancel leave
              </button>
            </>
          }
        >
          <p className="mb-3 text-sm">
            Cancel {cancelling.employeeName}'s {cancelling.typeName} for {leaveSpan(cancelling)}? The days go back to their balance and they are
            notified.
          </p>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="hr-cancel-note">
            Note <span className="text-muted font-normal">(optional)</span>
          </label>
          <input id="hr-cancel-note" className={inputClass} value={note} maxLength={500} onChange={(e) => setNote(e.target.value)} />
        </Modal>
      )}
    </div>
  )
}

/** Balances of every employee; HR can set a different number of days for one person and year. */
export function BalancesTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('leave.manage') ?? false
  const [year, setYear] = useState(() => new Date().getFullYear())
  const [rows, setRows] = useState<EmployeeBalances[] | null>(null)
  const [editing, setEditing] = useState<{ row: EmployeeBalances; balance: LeaveBalance } | null>(null)
  const [days, setDays] = useState('')
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    leaveApi
      .balances(year)
      .then((r) => live && (setRows(r), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load balances.'))
    return () => {
      live = false
    }
  }, [year, version])

  async function save(reset: boolean) {
    if (!editing) return
    setBusy(true)
    try {
      await leaveApi.setAllocation({
        employeeId: editing.row.employeeId,
        leaveTypeId: editing.balance.leaveTypeId,
        year,
        days: reset ? null : Number(days),
        note,
      })
      setEditing(null)
      setVersion((v) => v + 1)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
      setEditing(null)
    } finally {
      setBusy(false)
    }
  }

  const types = rows?.[0]?.balances ?? []
  return (
    <div>
      <div className="mb-4">
        <YearPicker year={year} onChange={setYear} />
      </div>
      <ErrorBanner message={error} />
      {!rows ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : rows.length === 0 ? (
        <EmptyState>No employees in {year}.</EmptyState>
      ) : (
        <>
          <div className="border-line overflow-x-auto rounded-xl border bg-white">
            <table className="w-full text-sm">
              <thead className="text-muted bg-slate-50 text-left text-xs uppercase">
                <tr>
                  <th className="px-4 py-3 font-semibold">Employee</th>
                  {types.map((t) => (
                    <th key={t.leaveTypeId} className="px-3 py-3 text-center font-semibold">
                      {t.code}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-line divide-y">
                {rows.map((r) => (
                  <tr key={r.employeeId}>
                    <td className="px-4 py-2">
                      <div className="font-medium">{r.name}</div>
                      <div className="text-muted text-xs">{r.employeeCode}</div>
                    </td>
                    {r.balances.map((b) => (
                      <td key={b.leaveTypeId} className="px-3 py-2 text-center">
                        {b.isPaid ? (
                          <button
                            className={'rounded px-2 py-1 ' + (canManage ? 'hover:bg-brand-50' : 'cursor-default')}
                            disabled={!canManage}
                            onClick={() => (setDays(String(b.allocated ?? 0)), setNote(''), setEditing({ row: r, balance: b }))}
                            title={`${b.used} used, ${b.pending} waiting${b.isOverride ? ' · set by HR' : ''}`}
                          >
                            <span className="font-semibold">{b.available}</span>
                            <span className="text-muted text-xs"> / {b.allocated}</span>
                            {b.isOverride && <sup className="text-brand-600">*</sup>}
                          </button>
                        ) : (
                          <span className="text-muted">{b.used} taken</span>
                        )}
                      </td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="text-muted mt-3 text-xs">
            Available / allocated days. New joiners get a share of the yearly days for the months left. * set by HR.
            {canManage && ' Click a number to change it for that person.'}
          </p>
        </>
      )}
      {editing && (
        <Modal
          title={`${editing.row.name} · ${editing.balance.name} ${year}`}
          onClose={() => setEditing(null)}
          footer={
            <>
              {editing.balance.isOverride && (
                <button className={secondaryButton} onClick={() => save(true)} disabled={busy}>
                  Back to standard
                </button>
              )}
              <button className={primaryButton} onClick={() => save(false)} disabled={busy || days === ''}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Save
              </button>
            </>
          }
        >
          <p className="text-muted mb-3 text-sm">
            Used {editing.balance.used}, waiting {editing.balance.pending}. Set the total days for {year} (whole or half days).
          </p>
          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className="mb-1.5 block text-sm font-medium" htmlFor="al-days">
                Days for the year
              </label>
              <input id="al-days" type="number" step="0.5" min="0" max="365" className={inputClass} value={days} onChange={(e) => setDays(e.target.value)} />
            </div>
            <div>
              <label className="mb-1.5 block text-sm font-medium" htmlFor="al-note">
                Note
              </label>
              <input id="al-note" className={inputClass} value={note} maxLength={300} onChange={(e) => setNote(e.target.value)} placeholder="e.g. carried forward" />
            </div>
          </div>
        </Modal>
      )}
    </div>
  )
}

function TypeForm(props: { type?: LeaveType; onClose: () => void; onSaved: () => void }) {
  const t = props.type
  const [code, setCode] = useState(t?.code ?? '')
  const [name, setName] = useState(t?.name ?? '')
  const [quota, setQuota] = useState(String(t?.annualQuota ?? 12))
  const [isPaid, setIsPaid] = useState(t?.isPaid ?? true)
  const [allowHalfDay, setAllowHalfDay] = useState(t?.allowHalfDay ?? true)
  const [isActive, setIsActive] = useState(t?.isActive ?? true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await leaveApi.saveType({ id: t?.id, code, name, annualQuota: isPaid ? Number(quota) : 0, isPaid, allowHalfDay, isActive })
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={t ? 'Edit leave type' : 'Add leave type'}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="lt-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="lt-form" onSubmit={submit} className="space-y-4">
        <div className="grid grid-cols-[6rem_1fr] gap-4">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="lt-code">
              Code
            </label>
            <input id="lt-code" className={inputClass + ' uppercase'} value={code} maxLength={10} onChange={(e) => setCode(e.target.value)} required />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="lt-name">
              Name
            </label>
            <input id="lt-name" className={inputClass} value={name} maxLength={100} onChange={(e) => setName(e.target.value)} required />
          </div>
        </div>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="accent-brand-500" checked={isPaid} onChange={(e) => setIsPaid(e.target.checked)} />
          Paid leave (unpaid leave has no limit and counts as loss of pay)
        </label>
        {isPaid && (
          <div className="w-40">
            <label className="mb-1.5 block text-sm font-medium" htmlFor="lt-quota">
              Days per year
            </label>
            <input id="lt-quota" type="number" step="0.5" min="0" max="365" className={inputClass} value={quota} onChange={(e) => setQuota(e.target.value)} />
          </div>
        )}
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="accent-brand-500" checked={allowHalfDay} onChange={(e) => setAllowHalfDay(e.target.checked)} />
          Can be taken as a half day
        </label>
        {t && (
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" className="accent-brand-500" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
            Active (staff can apply for it)
          </label>
        )}
      </form>
    </Modal>
  )
}

export function LeaveTypesTab() {
  const [types, setTypes] = useState<LeaveType[] | null>(null)
  const [editing, setEditing] = useState<LeaveType | 'new' | null>(null)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    leaveApi
      .types(true)
      .then((t) => live && (setTypes(t), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load leave types.'))
    return () => {
      live = false
    }
  }, [version])

  return (
    <div>
      <div className="mb-4 flex justify-end">
        <button className={primaryButton} onClick={() => setEditing('new')}>
          <Plus className="size-4" /> Add leave type
        </button>
      </div>
      <ErrorBanner message={error} />
      {types && (
        <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
          {types.map((t) => (
            <li key={t.id} className={'border-line rounded-xl border bg-white p-4 ' + (t.isActive ? '' : 'opacity-60')}>
              <div className="flex items-start justify-between gap-2">
                <div>
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge tone="brand">{t.code}</Badge>
                    <span className="font-semibold">{t.name}</span>
                    {!t.isActive && <Badge>Inactive</Badge>}
                  </div>
                  <p className="text-muted mt-1 text-sm">
                    {t.isPaid ? `${t.annualQuota} days a year, paid` : 'Unpaid (loss of pay), no limit'}
                    {t.allowHalfDay ? ' · half days allowed' : ''}
                  </p>
                </div>
                <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setEditing(t)} aria-label={`Edit ${t.name}`}>
                  <Pencil className="size-4" />
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
      {editing && (
        <TypeForm
          type={editing === 'new' ? undefined : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            setVersion((v) => v + 1)
          }}
        />
      )}
    </div>
  )
}
