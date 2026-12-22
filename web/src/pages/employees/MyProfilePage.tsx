import { useEffect, useState, type FormEvent } from 'react'
import { Loader2, Pencil, UserRound } from 'lucide-react'
import { ApiError, employeesApi, type Employee, type MyProfileUpdate } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { DocumentsPanel } from './DocumentsPanel'
import { Field } from './EmployeeForm'
import { BLOOD_GROUPS, MARITAL } from '../../lib/employeeOptions'
import { ProfileHeader, ProfileSections } from './ProfileView'

const KEYS: (keyof MyProfileUpdate)[] = [
  'phone',
  'alternatePhone',
  'personalEmail',
  'currentAddress',
  'permanentAddress',
  'maritalStatus',
  'bloodGroup',
  'emergencyContactName',
  'emergencyContactRelation',
  'emergencyContactPhone',
]

function EditMine(props: { e: Employee; onClose: () => void; onSaved: (e: Employee) => void }) {
  const [form, setForm] = useState<MyProfileUpdate>(() => Object.fromEntries(KEYS.map((k) => [k, props.e[k]])) as MyProfileUpdate)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const input = (key: keyof MyProfileUpdate, type = 'text', max = 100) => (
    <input
      id={`m-${key}`}
      type={type}
      className={inputClass}
      value={form[key] ?? ''}
      maxLength={max}
      onChange={(ev) => setForm({ ...form, [key]: ev.target.value || null })}
    />
  )
  const select = (key: keyof MyProfileUpdate, values: string[]) => (
    <select id={`m-${key}`} className={inputClass} value={form[key] ?? ''} onChange={(ev) => setForm({ ...form, [key]: ev.target.value || null })}>
      <option value="">—</option>
      {values.map((v) => (
        <option key={v}>{v}</option>
      ))}
    </select>
  )

  async function submit(ev: FormEvent) {
    ev.preventDefault()
    setBusy(true)
    setError(null)
    try {
      props.onSaved(await employeesApi.updateMine(form))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title="Edit my details"
      onClose={props.onClose}
      wide
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="mine-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="mine-form" onSubmit={submit} className="grid gap-4 sm:grid-cols-2">
        <Field id="m-phone" label="Phone">
          {input('phone', 'tel', 20)}
        </Field>
        <Field id="m-alternatePhone" label="Alternate phone">
          {input('alternatePhone', 'tel', 20)}
        </Field>
        <Field id="m-personalEmail" label="Personal email" wide>
          {input('personalEmail', 'email', 256)}
        </Field>
        <Field id="m-currentAddress" label="Current address" wide>
          {input('currentAddress', 'text', 500)}
        </Field>
        <Field id="m-permanentAddress" label="Permanent address" wide>
          {input('permanentAddress', 'text', 500)}
        </Field>
        <Field id="m-maritalStatus" label="Marital status">
          {select('maritalStatus', MARITAL)}
        </Field>
        <Field id="m-bloodGroup" label="Blood group">
          {select('bloodGroup', BLOOD_GROUPS)}
        </Field>
        <Field id="m-emergencyContactName" label="Emergency contact name">
          {input('emergencyContactName')}
        </Field>
        <Field id="m-emergencyContactRelation" label="Relation">
          {input('emergencyContactRelation', 'text', 50)}
        </Field>
        <Field id="m-emergencyContactPhone" label="Emergency contact phone">
          {input('emergencyContactPhone', 'tel', 20)}
        </Field>
        <p className="text-muted text-xs sm:col-span-2">Job, bank and PAN details are kept by HR. Ask HR to change them.</p>
      </form>
    </Modal>
  )
}

/** The signed-in person's own employee record. */
export function MyProfilePage() {
  const { user } = useAuth()
  const isHr = user?.permissions.includes('employees.manage') ?? false
  const [employee, setEmployee] = useState<Employee | null>(null)
  const [notLinked, setNotLinked] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [editing, setEditing] = useState(false)

  useEffect(() => {
    let live = true
    employeesApi
      .mine()
      .then((e) => live && setEmployee(e))
      .catch((err) => {
        if (!live) return
        if (err instanceof ApiError && err.status === 404) setNotLinked(true)
        else setError(err instanceof Error ? err.message : 'Could not load your profile.')
      })
    return () => {
      live = false
    }
  }, [])

  return (
    <div className="mx-auto max-w-6xl space-y-5 p-4 lg:p-8">
      <div>
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Self service</p>
        <h2 className="mt-1 text-2xl font-bold">My profile</h2>
      </div>
      <ErrorBanner message={error} />
      {notLinked ? (
        <div className="border-line rounded-2xl border bg-white p-8 text-center">
          <UserRound className="mx-auto size-10 text-slate-300" />
          <h3 className="mt-3 font-semibold">No employee record linked yet</h3>
          <p className="text-muted mt-1 text-sm">
            Your sign-in ({user?.email}) is not connected to an employee record. Ask HR to link it under Employees.
          </p>
        </div>
      ) : !employee ? (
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
              <button className={secondaryButton} onClick={() => setEditing(true)}>
                <Pencil className="size-4" /> Edit my details
              </button>
            }
          />
          <ProfileSections e={employee} />
          <DocumentsPanel employeeId={employee.id} canUpload canDelete={isHr} />
          {editing && (
            <EditMine
              e={employee}
              onClose={() => setEditing(false)}
              onSaved={(e) => {
                setEmployee(e)
                setEditing(false)
              }}
            />
          )}
        </>
      )}
    </div>
  )
}
