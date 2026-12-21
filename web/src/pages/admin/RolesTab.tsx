import { useEffect, useState } from 'react'
import { Loader2, Lock, Users } from 'lucide-react'
import { adminApi, type PermissionInfo, type RoleInfo } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, ErrorBanner } from '../../components/ui'
import { primaryButton, secondaryButton } from '../../components/styles'
import { roleLabel } from '../../lib/format'

function RoleCard(props: { role: RoleInfo; all: PermissionInfo[]; canManage: boolean; onSaved: (roles: RoleInfo[]) => void }) {
  const { role } = props
  const [draft, setDraft] = useState<string[]>(role.permissions)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const editable = props.canManage && role.editable
  const dirty = [...draft].sort().join() !== [...role.permissions].sort().join()


  const modules = [...new Set(props.all.map((p) => p.module))]

  async function save() {
    setBusy(true)
    setError(null)
    try {
      props.onSaved((await adminApi.setRolePermissions(role.id, draft)).roles)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="font-semibold">{roleLabel(role.name)}</h3>
          <p className="text-muted text-sm">{role.description}</p>
        </div>
        <div className="flex items-center gap-2">
          <Badge>
            <Users className="mr-1 size-3" /> {role.userCount} {role.userCount === 1 ? 'user' : 'users'}
          </Badge>
          {!role.editable && (
            <Badge tone="slate">
              <Lock className="mr-1 size-3" /> Fixed
            </Badge>
          )}
        </div>
      </div>

      <div className="mt-4 space-y-3">
        {modules.map((m) => (
          <div key={m}>
            <p className="text-muted mb-1.5 text-[11px] font-semibold tracking-[0.18em] uppercase">{m}</p>
            <div className="grid gap-1.5 sm:grid-cols-2">
              {props.all
                .filter((p) => p.module === m)
                .map((p) => (
                  <label key={p.key} className={'flex items-center gap-2 text-sm ' + (editable ? 'cursor-pointer' : 'text-slate-500')}>
                    <input
                      type="checkbox"
                      className="accent-brand-500"
                      checked={draft.includes(p.key)}
                      disabled={!editable}
                      onChange={(e) => setDraft(e.target.checked ? [...draft, p.key] : draft.filter((x) => x !== p.key))}
                    />
                    {p.label}
                  </label>
                ))}
            </div>
          </div>
        ))}
      </div>

      {error && <p className="mt-3 text-sm font-medium text-red-700">{error}</p>}
      {editable && dirty && (
        <div className="mt-4 flex justify-end gap-2">
          <button className={secondaryButton} onClick={() => setDraft(role.permissions)} disabled={busy}>
            Undo
          </button>
          <button className={primaryButton} onClick={save} disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />} Save permissions
          </button>
        </div>
      )}
    </section>
  )
}

export function RolesTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('roles.manage') ?? false
  const [roles, setRoles] = useState<RoleInfo[] | null>(null)
  const [all, setAll] = useState<PermissionInfo[]>([])
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    adminApi
      .listRoles()
      .then((r) => {
        setRoles(r.roles)
        setAll(r.allPermissions)
      })
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load roles.'))
  }, [])

  return (
    <div>
      <ErrorBanner message={error} />
      <p className="text-muted mb-4 text-sm">
        {canManage
          ? 'Tick what each role may do. Changes apply at once: people in that role are asked to sign in again.'
          : 'What each role may do. Ask a Super Administrator to change permissions.'}
      </p>
      {!roles ? (
        !error && (
          <div className="text-muted flex items-center gap-2 p-6 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading roles…
          </div>
        )
      ) : (
        <div className="grid gap-4 xl:grid-cols-2">
          {roles.map((r) => (
            <RoleCard key={r.id + ':' + r.permissions.join(',')} role={r} all={all} canManage={canManage} onSaved={setRoles} />
          ))}
        </div>
      )}
    </div>
  )
}
