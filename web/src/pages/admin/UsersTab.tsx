import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Check, Copy, KeyRound, Loader2, LockOpen, Pencil, Search, UserPlus } from 'lucide-react'
import { adminApi, type Paged, type RoleInfo, type UserListItem } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal, Pagination } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatDateTime, roleLabel } from '../../lib/format'

function StatusBadges({ u }: { u: UserListItem }) {
  return (
    <div className="flex flex-wrap gap-1">
      {u.isActive ? <Badge tone="green">Active</Badge> : <Badge tone="slate">Inactive</Badge>}
      {u.isLockedOut && <Badge tone="red">Locked</Badge>}
      {u.mustChangePassword && <Badge tone="amber">Password change due</Badge>}
    </div>
  )
}

function RolePicker(props: { roles: RoleInfo[]; value: string[]; onChange: (v: string[]) => void; canGrantSuper: boolean }) {
  return (
    <div className="grid gap-2 sm:grid-cols-2">
      {props.roles.map((r) => {
        const disabled = r.name === 'SuperAdmin' && !props.canGrantSuper
        const checked = props.value.includes(r.name)
        return (
          <label
            key={r.id}
            className={
              'flex cursor-pointer items-start gap-2 rounded-lg border p-2.5 text-sm ' +
              (checked ? 'border-brand-500 bg-brand-50' : 'border-line') +
              (disabled ? ' cursor-not-allowed opacity-50' : '')
            }
          >
            <input
              type="checkbox"
              className="accent-brand-500 mt-0.5"
              disabled={disabled}
              checked={checked}
              onChange={(e) => props.onChange(e.target.checked ? [...props.value, r.name] : props.value.filter((x) => x !== r.name))}
            />
            <span>
              <span className="font-medium">{roleLabel(r.name)}</span>
              <span className="text-muted block text-xs">{r.description}</span>
            </span>
          </label>
        )
      })}
    </div>
  )
}

export function TempPasswordNotice(props: { name: string; password: string; emailed: boolean; onClose: () => void }) {
  const { name, password, emailed, onClose } = props
  const [copied, setCopied] = useState(false)
  return (
    <Modal
      title="Temporary password"
      onClose={onClose}
      footer={
        <button className={primaryButton} onClick={onClose}>
          Done
        </button>
      }
    >
      <p className="text-sm">
        Give this password to <strong>{name}</strong> privately. It is shown only once; they must choose their own
        password when they first sign in.
      </p>
      {emailed && (
        <p className="mt-2 rounded-lg bg-emerald-50 px-3 py-2 text-sm text-emerald-800">
          It has also been emailed to them with a sign-in link.
        </p>
      )}
      <div className="border-line bg-surface mt-4 flex items-center justify-between gap-3 rounded-lg border px-4 py-3">
        <code className="font-mono text-lg tracking-wide" data-testid="temp-password">
          {password}
        </code>
        <button
          className={secondaryButton}
          onClick={() => {
            navigator.clipboard.writeText(password).then(() => setCopied(true))
          }}
        >
          {copied ? <Check className="size-4" /> : <Copy className="size-4" />}
          {copied ? 'Copied' : 'Copy'}
        </button>
      </div>
    </Modal>
  )
}

function UserForm(props: {
  roles: RoleInfo[]
  user?: UserListItem
  canGrantSuper: boolean
  onClose: () => void
  onSaved: (u: UserListItem, tempPassword?: string, emailed?: boolean) => void
}) {
  const editing = !!props.user
  const [fullName, setFullName] = useState(props.user?.fullName ?? '')
  const [email, setEmail] = useState(props.user?.email ?? '')
  const [roles, setRoles] = useState<string[]>(props.user?.roles ?? ['Employee'])
  const [isActive, setIsActive] = useState(props.user?.isActive ?? true)
  const [sendEmail, setSendEmail] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    setBusy(true)
    try {
      if (editing) props.onSaved(await adminApi.updateUser(props.user!.id, fullName, roles, isActive))
      else {
        const res = await adminApi.createUser(fullName, email, roles, sendEmail)
        props.onSaved(res.user, res.temporaryPassword, res.emailed)
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={editing ? 'Edit user' : 'Add user'}
      onClose={props.onClose}
      wide
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="user-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            {editing ? 'Save changes' : 'Create user'}
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="user-form" onSubmit={submit} className="space-y-4">
        <div className="grid gap-4 sm:grid-cols-2">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="u-name">
              Full name
            </label>
            <input id="u-name" className={inputClass} value={fullName} onChange={(e) => setFullName(e.target.value)} required />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="u-email">
              Email
            </label>
            <input
              id="u-email"
              type="email"
              className={inputClass + (editing ? ' bg-slate-50 text-slate-500' : '')}
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              disabled={editing}
              required
            />
          </div>
        </div>
        <div>
          <p className="mb-1.5 text-sm font-medium">Roles</p>
          <RolePicker roles={props.roles} value={roles} onChange={setRoles} canGrantSuper={props.canGrantSuper} />
        </div>
        {editing && (
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" className="accent-brand-500" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
            Active — can sign in
          </label>
        )}
        {!editing && (
          <div className="space-y-1">
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" className="accent-brand-500" checked={sendEmail} onChange={(e) => setSendEmail(e.target.checked)} />
              Email the sign-in details to this person
            </label>
            <p className="text-muted text-xs">A temporary password is generated and shown to you once after you create the user.</p>
          </div>
        )}
      </form>
    </Modal>
  )
}

export function UsersTab() {
  const { user: me } = useAuth()
  const canManage = me?.permissions.includes('users.manage') ?? false
  const canGrantSuper = me?.roles.includes('SuperAdmin') ?? false

  const [data, setData] = useState<Paged<UserListItem> | null>(null)
  const [roles, setRoles] = useState<RoleInfo[]>([])
  const [search, setSearch] = useState('')
  const [role, setRole] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [editing, setEditing] = useState<UserListItem | 'new' | null>(null)
  const [temp, setTemp] = useState<{ name: string; password: string; emailed: boolean } | null>(null)
  const [resetting, setResetting] = useState<UserListItem | null>(null)
  const [resetEmail, setResetEmail] = useState(true)
  const [busyId, setBusyId] = useState<string | null>(null)

  const load = useCallback(async () => {
    setLoading(true)
    setError(null)
    try {
      setData(await adminApi.listUsers({ search, role, status, page, pageSize: 20 }))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not load users.')
    } finally {
      setLoading(false)
    }
  }, [search, role, status, page])

  useEffect(() => {
    const t = setTimeout(load, 250) // small debounce while typing in search
    return () => clearTimeout(t)
  }, [load])

  useEffect(() => {
    adminApi
      .listRoles()
      .then((r) => setRoles(r.roles))
      .catch(() => {
        /* without roles.read the role filter stays empty */
      })
  }, [])

  async function act(u: UserListItem, kind: 'unlock' | 'reset') {
    setBusyId(u.id)
    setError(null)
    try {
      if (kind === 'unlock') await adminApi.unlockUser(u.id)
      else {
        const res = await adminApi.resetPassword(u.id, resetEmail)
        setResetting(null)
        setTemp({ name: u.fullName, password: res.temporaryPassword, emailed: res.emailed })
      }
      await load()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Action failed.')
    } finally {
      setBusyId(null)
    }
  }

  const actions = (u: UserListItem) =>
    canManage && (
      <div className="flex flex-wrap gap-1 lg:flex-nowrap">
        <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setEditing(u)} title="Edit">
          <Pencil className="size-4" />
          <span className="lg:sr-only">Edit</span>
        </button>
        {u.isLockedOut && (
          <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => act(u, 'unlock')} disabled={busyId === u.id} title="Unlock">
            <LockOpen className="size-4" />
            <span className="lg:sr-only">Unlock</span>
          </button>
        )}
        <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => (setResetEmail(true), setResetting(u))} disabled={busyId === u.id} title="Reset password">
          <KeyRound className="size-4" />
          <span className="lg:sr-only">Reset password</span>
        </button>
      </div>
    )

  return (
    <div>
      <div className="mb-4 flex flex-col gap-3 lg:flex-row lg:items-center">
        <div className="relative flex-1">
          <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
          <input
            className={inputClass + ' pl-9'}
            placeholder="Search name or email"
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPage(1)
            }}
          />
        </div>
        <div className="flex gap-2">
          <select
            className={inputClass + ' lg:w-48'}
            value={role}
            onChange={(e) => {
              setRole(e.target.value)
              setPage(1)
            }}
            aria-label="Filter by role"
          >
            <option value="">All roles</option>
            {roles.map((r) => (
              <option key={r.id} value={r.name}>
                {roleLabel(r.name)}
              </option>
            ))}
          </select>
          <select
            className={inputClass + ' lg:w-36'}
            value={status}
            onChange={(e) => {
              setStatus(e.target.value)
              setPage(1)
            }}
            aria-label="Filter by status"
          >
            <option value="">All statuses</option>
            <option value="active">Active</option>
            <option value="inactive">Inactive</option>
            <option value="locked">Locked</option>
          </select>
        </div>
        {canManage && (
          <button className={primaryButton} onClick={() => setEditing('new')}>
            <UserPlus className="size-4" /> Add user
          </button>
        )}
      </div>

      <ErrorBanner message={error} />

      {loading && !data ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading users…
        </div>
      ) : data && data.items.length === 0 ? (
        <EmptyState>No users match these filters.</EmptyState>
      ) : (
        data && (
          <>
            {/* Laptop / desktop: table */}
            <div className="border-line hidden overflow-hidden rounded-xl border bg-white lg:block">
              <table className="w-full text-sm">
                <thead className="text-muted bg-slate-50 text-left text-xs tracking-wide uppercase">
                  <tr>
                    <th className="px-4 py-3 font-semibold">Name</th>
                    <th className="px-4 py-3 font-semibold">Roles</th>
                    <th className="px-4 py-3 font-semibold">Status</th>
                    <th className="px-4 py-3 font-semibold">Last sign-in</th>
                    {canManage && <th className="px-4 py-3 font-semibold">Actions</th>}
                  </tr>
                </thead>
                <tbody className="divide-line divide-y">
                  {data.items.map((u) => (
                    <tr key={u.id} className="hover:bg-slate-50/60">
                      <td className="px-4 py-3">
                        <div className="font-medium">{u.fullName}</div>
                        <div className="text-muted text-xs">{u.email}</div>
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex flex-wrap gap-1">
                          {u.roles.map((r) => (
                            <Badge key={r} tone="brand">
                              {roleLabel(r)}
                            </Badge>
                          ))}
                        </div>
                      </td>
                      <td className="px-4 py-3">
                        <StatusBadges u={u} />
                      </td>
                      <td className="text-muted px-4 py-3">{formatDateTime(u.lastLoginAtUtc)}</td>
                      {canManage && <td className="px-4 py-3">{actions(u)}</td>}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {/* Phone / tablet: cards */}
            <ul className="space-y-3 lg:hidden">
              {data.items.map((u) => (
                <li key={u.id} className="border-line rounded-xl border bg-white p-4">
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <div className="font-medium">{u.fullName}</div>
                      <div className="text-muted text-xs">{u.email}</div>
                    </div>
                    <StatusBadges u={u} />
                  </div>
                  <div className="mt-2 flex flex-wrap gap-1">
                    {u.roles.map((r) => (
                      <Badge key={r} tone="brand">
                        {roleLabel(r)}
                      </Badge>
                    ))}
                  </div>
                  <div className="text-muted mt-2 text-xs">Last sign-in: {formatDateTime(u.lastLoginAtUtc)}</div>
                  {canManage && <div className="mt-3">{actions(u)}</div>}
                </li>
              ))}
            </ul>

            <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />
          </>
        )
      )}

      {editing && (
        <UserForm
          roles={roles}
          user={editing === 'new' ? undefined : editing}
          canGrantSuper={canGrantSuper}
          onClose={() => setEditing(null)}
          onSaved={(u, password, emailed) => {
            setEditing(null)
            if (password) setTemp({ name: u.fullName, password, emailed: emailed ?? false })
            load()
          }}
        />
      )}
      {resetting && (
        <Modal
          title="Reset password"
          onClose={() => setResetting(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setResetting(null)}>
                Cancel
              </button>
              <button className={primaryButton} onClick={() => act(resetting, 'reset')} disabled={busyId === resetting.id}>
                {busyId === resetting.id && <Loader2 className="size-4 animate-spin" />} Reset password
              </button>
            </>
          }
        >
          <p className="text-sm">
            Reset the password for <strong>{resetting.fullName}</strong>? They are signed out everywhere and must choose a
            new password at their next sign-in.
          </p>
          <label className="mt-4 flex items-center gap-2 text-sm">
            <input type="checkbox" className="accent-brand-500" checked={resetEmail} onChange={(e) => setResetEmail(e.target.checked)} />
            Email the new temporary password to {resetting.email}
          </label>
        </Modal>
      )}
      {temp && <TempPasswordNotice name={temp.name} password={temp.password} emailed={temp.emailed} onClose={() => setTemp(null)} />}
    </div>
  )
}
