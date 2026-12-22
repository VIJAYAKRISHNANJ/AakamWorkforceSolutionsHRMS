import { useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { ArrowLeft, Loader2 } from 'lucide-react'
import {
  employeesApi,
  orgApi,
  type Department,
  type Designation,
  type Employee,
  type EmployeeInput,
  type EmployeeListItem,
} from '../../lib/api'
import { ErrorBanner } from '../../components/ui'
import { BLOOD_GROUPS, GENDERS, MARITAL } from '../../lib/employeeOptions'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'

const EMPTY: EmployeeInput = {
  employeeCode: null,
  firstName: '',
  lastName: null,
  gender: null,
  dateOfBirth: null,
  maritalStatus: null,
  bloodGroup: null,
  workEmail: null,
  personalEmail: null,
  phone: null,
  alternatePhone: null,
  currentAddress: null,
  permanentAddress: null,
  departmentId: null,
  designationId: null,
  managerId: null,
  dateOfJoining: null,
  employmentType: 'Permanent',
  status: 'Active',
  exitDate: null,
  workLocation: null,
  bankName: null,
  bankAccountNumber: null,
  bankIfsc: null,
  pan: null,
  uan: null,
  esiNumber: null,
  emergencyContactName: null,
  emergencyContactRelation: null,
  emergencyContactPhone: null,
}


function toInput(e: Employee): EmployeeInput {
  const input = { ...EMPTY }
  for (const key of Object.keys(EMPTY) as (keyof EmployeeInput)[]) (input as Record<string, unknown>)[key] = e[key as keyof Employee] ?? null
  return input
}

export function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <h3 className="mb-4 font-semibold">{title}</h3>
      <div className="grid gap-4 sm:grid-cols-2">{children}</div>
    </section>
  )
}

export function Field(props: { id: string; label: string; wide?: boolean; hint?: string; children: ReactNode }) {
  return (
    <div className={props.wide ? 'sm:col-span-2' : ''}>
      <label className="mb-1.5 block text-sm font-medium" htmlFor={props.id}>
        {props.label}
      </label>
      {props.children}
      {props.hint && <p className="text-muted mt-1 text-xs">{props.hint}</p>}
    </div>
  )
}

export function EmployeeForm() {
  const { id } = useParams()
  const editing = !!id
  const navigate = useNavigate()
  const [form, setForm] = useState<EmployeeInput | null>(editing ? null : EMPTY)
  const [departments, setDepartments] = useState<Department[]>([])
  const [designations, setDesignations] = useState<Designation[]>([])
  const [people, setPeople] = useState<EmployeeListItem[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    Promise.all([orgApi.departments(true), orgApi.designations(true), employeesApi.list({ status: 'all', pageSize: 100 })])
      .then(([d, g, p]) => {
        setDepartments(d)
        setDesignations(g)
        setPeople(p.items.filter((x) => x.id !== id))
      })
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load lists.'))
    if (id)
      employeesApi
        .get(id)
        .then((e) => setForm(toInput(e)))
        .catch((err) => setError(err instanceof Error ? err.message : 'Could not load the employee.'))
  }, [id])

  if (!form)
    return (
      <div className="mx-auto max-w-5xl p-4 lg:p-8">
        <ErrorBanner message={error} />
        {!error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )}
      </div>
    )

  const set = <K extends keyof EmployeeInput>(key: K, value: EmployeeInput[K]) => setForm({ ...form, [key]: value })
  const text = (key: keyof EmployeeInput, opts: { type?: string; placeholder?: string; upper?: boolean; max?: number; required?: boolean } = {}) => (
    <input
      id={`e-${key}`}
      type={opts.type ?? 'text'}
      className={inputClass + (opts.upper ? ' uppercase' : '')}
      value={(form[key] as string | null) ?? ''}
      onChange={(e) => set(key, (e.target.value || null) as never)}
      placeholder={opts.placeholder}
      maxLength={opts.max}
      required={opts.required}
    />
  )
  const select = (key: keyof EmployeeInput, options: { value: string; label: string }[], blank = '—') => (
    <select id={`e-${key}`} className={inputClass} value={(form[key] as string | null) ?? ''} onChange={(e) => set(key, (e.target.value || null) as never)}>
      {blank && <option value="">{blank}</option>}
      {options.map((o) => (
        <option key={o.value} value={o.value}>
          {o.label}
        </option>
      ))}
    </select>
  )
  const plain = (values: string[]) => values.map((v) => ({ value: v, label: v }))

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const saved = editing ? await employeesApi.update(id!, form!) : await employeesApi.create(form!)
      navigate(`/employees/${saved.id}`)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
      window.scrollTo({ top: 0, behavior: 'smooth' })
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={submit} className="mx-auto max-w-5xl space-y-5 p-4 lg:p-8">
      <div className="flex items-center gap-3">
        <Link to={editing ? `/employees/${id}` : '/employees'} className={secondaryButton + ' p-2'} aria-label="Back">
          <ArrowLeft className="size-4" />
        </Link>
        <h2 className="text-2xl font-bold">{editing ? 'Edit employee' : 'Add employee'}</h2>
      </div>

      <ErrorBanner message={error} />

      <Section title="Basic details">
        <Field id="e-firstName" label="First name *">
          {text('firstName', { required: true, max: 100 })}
        </Field>
        <Field id="e-lastName" label="Last name">
          {text('lastName', { max: 100 })}
        </Field>
        <Field id="e-employeeCode" label="Employee code" hint={editing ? undefined : 'Leave blank to get the next EMP number.'}>
          {text('employeeCode', { upper: true, max: 20, placeholder: editing ? undefined : 'EMP0001' })}
        </Field>
        <Field id="e-workEmail" label="Work email" hint="Becomes their sign-in.">
          {text('workEmail', { type: 'email', max: 256 })}
        </Field>
        <Field id="e-phone" label="Phone">
          {text('phone', { type: 'tel', max: 20, placeholder: '98765 43210' })}
        </Field>
      </Section>

      <Section title="Job">
        <Field id="e-departmentId" label="Department">
          {select('departmentId', departments.filter((d) => d.isActive || d.id === form.departmentId).map((d) => ({ value: d.id, label: `${d.name} (${d.code})` })))}
        </Field>
        <Field id="e-designationId" label="Designation">
          {select('designationId', designations.filter((d) => d.isActive || d.id === form.designationId).map((d) => ({ value: d.id, label: d.name })))}
        </Field>
        <Field id="e-managerId" label="Reports to">
          {select('managerId', people.filter((p) => p.status !== 'Exited' || p.id === form.managerId).map((p) => ({ value: p.id, label: `${p.fullName} (${p.employeeCode})` })), 'No manager')}
        </Field>
        <Field id="e-dateOfJoining" label="Date of joining *">
          {text('dateOfJoining', { type: 'date', required: true })}
        </Field>
        <Field id="e-employmentType" label="Employment type">
          {select('employmentType', plain(['Permanent', 'Probation', 'Contract', 'Intern']), '')}
        </Field>
        <Field id="e-workLocation" label="Work location">
          {text('workLocation', { max: 100, placeholder: 'Head office' })}
        </Field>
        <Field id="e-status" label="Status">
          {select('status', [
            { value: 'Active', label: 'Active' },
            { value: 'OnNotice', label: 'On notice' },
            { value: 'Exited', label: 'Left the company' },
          ], '')}
        </Field>
        {form.status !== 'Active' && (
          <Field id="e-exitDate" label={form.status === 'Exited' ? 'Last working day *' : 'Last working day'} hint={form.status === 'Exited' ? 'Their sign-in is switched off when you save.' : undefined}>
            {text('exitDate', { type: 'date', required: form.status === 'Exited' })}
          </Field>
        )}
      </Section>

      <Section title="Personal">
        <Field id="e-gender" label="Gender">
          {select('gender', plain(GENDERS))}
        </Field>
        <Field id="e-dateOfBirth" label="Date of birth">
          {text('dateOfBirth', { type: 'date' })}
        </Field>
        <Field id="e-maritalStatus" label="Marital status">
          {select('maritalStatus', plain(MARITAL))}
        </Field>
        <Field id="e-bloodGroup" label="Blood group">
          {select('bloodGroup', plain(BLOOD_GROUPS))}
        </Field>
        <Field id="e-personalEmail" label="Personal email">
          {text('personalEmail', { type: 'email', max: 256 })}
        </Field>
        <Field id="e-alternatePhone" label="Alternate phone">
          {text('alternatePhone', { type: 'tel', max: 20 })}
        </Field>
        <Field id="e-currentAddress" label="Current address" wide>
          {text('currentAddress', { max: 500 })}
        </Field>
        <Field id="e-permanentAddress" label="Permanent address" wide>
          {text('permanentAddress', { max: 500 })}
        </Field>
      </Section>

      <Section title="Bank and statutory">
        <Field id="e-bankName" label="Bank name">
          {text('bankName', { max: 100, placeholder: 'State Bank of India' })}
        </Field>
        <Field id="e-bankAccountNumber" label="Account number">
          {text('bankAccountNumber', { max: 20, placeholder: '9 to 18 digits' })}
        </Field>
        <Field id="e-bankIfsc" label="IFSC">
          {text('bankIfsc', { upper: true, max: 11, placeholder: 'SBIN0001234' })}
        </Field>
        <Field id="e-pan" label="PAN">
          {text('pan', { upper: true, max: 10, placeholder: 'ABCDE1234F' })}
        </Field>
        <Field id="e-uan" label="UAN (PF)">
          {text('uan', { max: 12, placeholder: '12 digits' })}
        </Field>
        <Field id="e-esiNumber" label="ESI number">
          {text('esiNumber', { max: 17, placeholder: '10 or 17 digits' })}
        </Field>
      </Section>

      <Section title="Emergency contact">
        <Field id="e-emergencyContactName" label="Name">
          {text('emergencyContactName', { max: 100 })}
        </Field>
        <Field id="e-emergencyContactRelation" label="Relation">
          {text('emergencyContactRelation', { max: 50, placeholder: 'Mother' })}
        </Field>
        <Field id="e-emergencyContactPhone" label="Phone">
          {text('emergencyContactPhone', { type: 'tel', max: 20 })}
        </Field>
      </Section>

      <div className="flex justify-end gap-2">
        <Link to={editing ? `/employees/${id}` : '/employees'} className={secondaryButton}>
          Cancel
        </Link>
        <button className={primaryButton} disabled={busy}>
          {busy && <Loader2 className="size-4 animate-spin" />}
          {editing ? 'Save changes' : 'Add employee'}
        </button>
      </div>
    </form>
  )
}
