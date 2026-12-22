import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Loader2, Pencil, Plus } from 'lucide-react'
import { orgApi } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'

/** A department or designation: designations simply have no code. */
interface Item {
  id: string
  code?: string
  name: string
  description: string | null
  isActive: boolean
}

interface Config {
  noun: string
  hasCode: boolean
  namePlaceholder: string
  load: (includeInactive: boolean) => Promise<Item[]>
  save: (item: { id?: string; code: string; name: string; description: string; isActive: boolean }) => Promise<Item>
}

function ItemForm(props: { config: Config; item?: Item; onClose: () => void; onSaved: () => void }) {
  const { config, item } = props
  const [code, setCode] = useState(item?.code ?? '')
  const [name, setName] = useState(item?.name ?? '')
  const [description, setDescription] = useState(item?.description ?? '')
  const [isActive, setIsActive] = useState(item?.isActive ?? true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await config.save({ id: item?.id, code, name, description, isActive })
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={(item ? 'Edit ' : 'Add ') + config.noun}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="master-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            {item ? 'Save changes' : 'Add'}
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="master-form" onSubmit={submit} className="space-y-4">
        <div className={config.hasCode ? 'grid gap-4 sm:grid-cols-[8rem_1fr]' : ''}>
          {config.hasCode && (
            <div>
              <label className="mb-1.5 block text-sm font-medium" htmlFor="m-code">
                Code
              </label>
              <input
                id="m-code"
                className={inputClass + ' uppercase'}
                value={code}
                onChange={(e) => setCode(e.target.value)}
                placeholder="HR"
                maxLength={20}
                required
              />
            </div>
          )}
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="m-name">
              Name
            </label>
            <input
              id="m-name"
              className={inputClass}
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder={config.namePlaceholder}
              maxLength={100}
              required
            />
          </div>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="m-desc">
            Description <span className="text-muted font-normal">(optional)</span>
          </label>
          <textarea
            id="m-desc"
            className={inputClass}
            rows={3}
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            maxLength={500}
          />
        </div>
        {item && (
          <div>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" className="accent-brand-500" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
              Active
            </label>
            <p className="text-muted mt-1 text-xs">Inactive {config.noun}s stay on old records but can't be chosen for new ones.</p>
          </div>
        )}
      </form>
    </Modal>
  )
}

function MasterListTab({ config }: { config: Config }) {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('company.manage') ?? false
  const [items, setItems] = useState<Item[] | null>(null)
  const [showInactive, setShowInactive] = useState(false)
  const [editing, setEditing] = useState<Item | 'new' | null>(null)
  const [error, setError] = useState<string | null>(null)

  const load = useCallback(async () => {
    try {
      const list = await config.load(showInactive)
      setItems(list)
      setError(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load.')
    }
  }, [config, showInactive])

  useEffect(() => {
    let live = true
    config
      .load(showInactive)
      .then((list) => live && (setItems(list), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load.'))
    return () => {
      live = false
    }
  }, [config, showInactive])

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="accent-brand-500" checked={showInactive} onChange={(e) => setShowInactive(e.target.checked)} />
          Show inactive
        </label>
        {canManage && (
          <button className={primaryButton} onClick={() => setEditing('new')}>
            <Plus className="size-4" /> Add {config.noun}
          </button>
        )}
      </div>

      <ErrorBanner message={error} />

      {!items ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading…
        </div>
      ) : items.length === 0 ? (
        <EmptyState>
          No {config.noun}s yet.{canManage && ` Use “Add ${config.noun}” to create the first one.`}
        </EmptyState>
      ) : (
        <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
          {items.map((i) => (
            <li key={i.id} className={'border-line rounded-xl border bg-white p-4 ' + (i.isActive ? '' : 'opacity-60')}>
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    {i.code && <Badge tone="brand">{i.code}</Badge>}
                    <span className="font-semibold">{i.name}</span>
                    {!i.isActive && <Badge>Inactive</Badge>}
                  </div>
                  {i.description && <p className="text-muted mt-1 text-sm">{i.description}</p>}
                </div>
                {canManage && (
                  <button className={secondaryButton + ' shrink-0 px-2.5 py-1.5'} onClick={() => setEditing(i)} title="Edit" aria-label={`Edit ${i.name}`}>
                    <Pencil className="size-4" />
                  </button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}

      {editing && (
        <ItemForm
          config={config}
          item={editing === 'new' ? undefined : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            load()
          }}
        />
      )}
    </div>
  )
}

const DEPARTMENTS: Config = {
  noun: 'department',
  hasCode: true,
  namePlaceholder: 'Human Resources',
  load: orgApi.departments,
  save: orgApi.saveDepartment,
}

const DESIGNATIONS: Config = {
  noun: 'designation',
  hasCode: false,
  namePlaceholder: 'Senior Recruiter',
  load: orgApi.designations,
  save: ({ id, name, description, isActive }) => orgApi.saveDesignation({ id, name, description, isActive }),
}

export const DepartmentsTab = () => <MasterListTab config={DEPARTMENTS} />
export const DesignationsTab = () => <MasterListTab config={DESIGNATIONS} />
