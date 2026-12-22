import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ArrowLeft, KeyRound, Link2, Loader2, Pencil, Unlink, UserPlus } from 'lucide-react'
import { employeesApi, type Employee } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { TempPasswordNotice } from '../admin/UsersTab'
import { DocumentsPanel } from './DocumentsPanel'
import { ProfileHeader, ProfileSections } from './ProfileView'

/** The employee's sign-in: create one from the work email, link an existing user, or unlink. */
function AccountPanel(props: { e: Employee; onChanged: (e: Employee) => void }) {
  const { e } = props
  const [mode, setMode] = useState<'create' | 'link' | 'unlink' | null>(null)
  const [sendEmail, setSendEmail] = useState(true)
  const [users, setUsers] = useState<{ id: string; fullName: string; email: string }[] | null>(null)
  const [linkId, setLinkId] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [temp, setTemp] = useState<{ password: string; emailed: boolean } | null>(null)

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setError(null)
    try {
      await action()
      setMode(null)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Action failed.')
    } finally {
      setBusy(false)
    }
  }

  const openLink = () => {
    setMode('link')
    setError(null)
    employeesApi
      .linkableUsers()
      .then((u) => {
        setUsers(u)
        setLinkId(u[0]?.id ?? '')
      })
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load users.'))
  }

  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <h3 className="mb-3 font-semibold">Sign-in account</h3>
      {e.userId ? (
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="text-sm">
            <span className="font-medium">{e.accountEmail}</span>{' '}
            {e.accountActive ? <Badge tone="green">Can sign in</Badge> : <Badge>Switched off</Badge>}
          </div>
          <button className={secondaryButton} onClick={() => setMode('unlink')}>
            <Unlink className="size-4" /> Unlink
          </button>
        </div>
      ) : (
        <div className="space-y-3">
          <p className="text-muted text-sm">
            No sign-in yet. Create one so {e.firstName} can see their profile on a phone or laptop.
          </p>
          <div className="flex flex-wrap gap-2">
            <button className={primaryButton} onClick={() => (setMode('create'), setError(null))} disabled={e.status === 'Exited'}>
              <UserPlus className="size-4" /> Create sign-in
            </button>
            <button className={secondaryButton} onClick={openLink}>
              <Link2 className="size-4" /> Link existing user
            </button>
          </div>
        </div>
      )}

      {mode === 'create' && (
        <Modal
          title="Create sign-in account"
          onClose={() => setMode(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setMode(null)}>
                Cancel
              </button>
              <button
                className={primaryButton}
                disabled={busy}
                onClick={() =>
                  run(async () => {
                    const res = await employeesApi.createAccount(e.id, sendEmail)
                    setTemp({ password: res.temporaryPassword, emailed: res.emailed })
                    props.onChanged(await employeesApi.get(e.id))
                  })
                }
              >
                {busy ? <Loader2 className="size-4 animate-spin" /> : <KeyRound className="size-4" />}
                Create
              </button>
            </>
          }
        >
          <ErrorBanner message={error} />
          <p className="text-sm">
            {e.fullName} will sign in with <strong>{e.workEmail ?? 'their work email (add one first)'}</strong> and the Employee role. You will see a
            temporary password once; they must change it at first sign-in.
          </p>
          <label className="mt-4 flex items-center gap-2 text-sm">
            <input type="checkbox" className="accent-brand-500" checked={sendEmail} onChange={(ev) => setSendEmail(ev.target.checked)} />
            Also email the sign-in details to them
          </label>
        </Modal>
      )}

      {mode === 'link' && (
        <Modal
          title="Link an existing user"
          onClose={() => setMode(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setMode(null)}>
                Cancel
              </button>
              <button
                className={primaryButton}
                disabled={busy || !linkId}
                onClick={() => run(async () => props.onChanged(await employeesApi.linkAccount(e.id, linkId)))}
              >
                {busy && <Loader2 className="size-4 animate-spin" />}
                Link
              </button>
            </>
          }
        >
          <ErrorBanner message={error} />
          {!users ? (
            <div className="text-muted flex items-center gap-2 text-sm">
              <Loader2 className="size-4 animate-spin" /> Loading users…
            </div>
          ) : users.length === 0 ? (
            <p className="text-sm">Every user is already linked to an employee.</p>
          ) : (
            <select className={inputClass} value={linkId} onChange={(ev) => setLinkId(ev.target.value)} aria-label="User to link">
              {users.map((u) => (
                <option key={u.id} value={u.id}>
                  {u.fullName} — {u.email}
                </option>
              ))}
            </select>
          )}
        </Modal>
      )}

      {mode === 'unlink' && (
        <Modal
          title="Unlink sign-in"
          onClose={() => setMode(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setMode(null)}>
                Cancel
              </button>
              <button className={primaryButton} disabled={busy} onClick={() => run(async () => props.onChanged(await employeesApi.unlinkAccount(e.id)))}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Unlink
              </button>
            </>
          }
        >
          <ErrorBanner message={error} />
          <p className="text-sm">
            {e.accountEmail} will no longer be connected to this record. The sign-in itself is not deleted; switch it off under Users &amp; Roles if
            needed.
          </p>
        </Modal>
      )}

      {temp && <TempPasswordNotice name={e.fullName} password={temp.password} emailed={temp.emailed} onClose={() => setTemp(null)} />}
    </section>
  )
}

export function EmployeeProfilePage() {
  const { id } = useParams()
  const { user } = useAuth()
  const canManage = user?.permissions.includes('employees.manage') ?? false
  const [employee, setEmployee] = useState<Employee | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    employeesApi
      .get(id!)
      .then((e) => live && setEmployee(e))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the employee.'))
    return () => {
      live = false
    }
  }, [id])

  return (
    <div className="mx-auto max-w-6xl space-y-5 p-4 lg:p-8">
      <Link to="/employees" className="text-muted hover:text-ink inline-flex items-center gap-1 text-sm">
        <ArrowLeft className="size-4" /> All employees
      </Link>
      <ErrorBanner message={error} />
      {!employee ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : (
        <>
          <ProfileHeader
            e={employee}
            actions={
              canManage && (
                <Link to={`/employees/${employee.id}/edit`} className={secondaryButton}>
                  <Pencil className="size-4" /> Edit
                </Link>
              )
            }
          />
          {canManage && <AccountPanel e={employee} onChanged={setEmployee} />}
          <ProfileSections e={employee} />
          <DocumentsPanel employeeId={employee.id} canUpload={canManage} canDelete={canManage} />
        </>
      )}
    </div>
  )
}
