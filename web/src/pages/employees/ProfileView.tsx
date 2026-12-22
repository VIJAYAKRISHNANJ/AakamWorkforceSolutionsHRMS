import { useState, type ReactNode } from 'react'
import { Eye, EyeOff } from 'lucide-react'
import type { Employee } from '../../lib/api'
import { Badge } from '../../components/ui'
import { employeeStatusLabel, formatDate } from '../../lib/format'
import { initials } from '../../lib/employeeOptions'


export function StatusBadge({ status }: { status: string }) {
  return <Badge tone={status === 'Active' ? 'green' : status === 'OnNotice' ? 'amber' : 'slate'}>{employeeStatusLabel(status)}</Badge>
}

function Card({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <h3 className="mb-4 font-semibold">{title}</h3>
      <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2">{children}</dl>
    </section>
  )
}

function Item({ label, value, wide }: { label: string; value: ReactNode; wide?: boolean }) {
  return (
    <div className={wide ? 'sm:col-span-2' : ''}>
      <dt className="text-muted text-xs font-medium tracking-wide uppercase">{label}</dt>
      <dd className="mt-0.5 text-sm break-words whitespace-pre-line">{value || '—'}</dd>
    </div>
  )
}

/** A number shown as ••••1234 until the viewer chooses to reveal it (for shared screens). */
function Secret({ value }: { value: string | null }) {
  const [shown, setShown] = useState(false)
  if (!value) return <>—</>
  const masked = value.length <= 4 ? '••••' : '•'.repeat(value.length - 4) + value.slice(-4)
  return (
    <span className="inline-flex items-center gap-2">
      <span className="font-mono">{shown ? value : masked}</span>
      <button type="button" className="text-muted hover:text-ink" onClick={() => setShown(!shown)} aria-label={shown ? 'Hide' : 'Show'}>
        {shown ? <EyeOff className="size-4" /> : <Eye className="size-4" />}
      </button>
    </span>
  )
}

/** Header card with name, code, job and status. */
export function ProfileHeader({ e, actions }: { e: Employee; actions?: ReactNode }) {
  return (
    <section className="border-line flex flex-col gap-4 rounded-xl border bg-white p-5 sm:flex-row sm:items-center">
      <div className="bg-brand-gradient flex size-16 shrink-0 items-center justify-center rounded-2xl text-xl font-bold text-white">
        {initials(e.fullName)}
      </div>
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-2">
          <h2 className="text-xl font-bold">{e.fullName}</h2>
          <StatusBadge status={e.status} />
        </div>
        <p className="text-muted text-sm">
          {e.employeeCode}
          {e.designationName && ` · ${e.designationName}`}
          {e.departmentName && ` · ${e.departmentName}`}
        </p>
      </div>
      {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
    </section>
  )
}

/** Every section of an employee record, read only. */
export function ProfileSections({ e }: { e: Employee }) {
  return (
    <div className="grid gap-5 lg:grid-cols-2">
      <Card title="Job">
        <Item label="Department" value={e.departmentName} />
        <Item label="Designation" value={e.designationName} />
        <Item label="Reports to" value={e.managerName} />
        <Item label="Employment type" value={e.employmentType} />
        <Item label="Date of joining" value={formatDate(e.dateOfJoining)} />
        <Item label="Work location" value={e.workLocation} />
        {e.status !== 'Active' && <Item label="Last working day" value={formatDate(e.exitDate)} />}
      </Card>

      <Card title="Contact">
        <Item label="Work email" value={e.workEmail} />
        <Item label="Personal email" value={e.personalEmail} />
        <Item label="Phone" value={e.phone} />
        <Item label="Alternate phone" value={e.alternatePhone} />
        <Item label="Current address" value={e.currentAddress} wide />
        <Item label="Permanent address" value={e.permanentAddress} wide />
      </Card>

      <Card title="Personal">
        <Item label="Gender" value={e.gender} />
        <Item label="Date of birth" value={formatDate(e.dateOfBirth)} />
        <Item label="Marital status" value={e.maritalStatus} />
        <Item label="Blood group" value={e.bloodGroup} />
      </Card>

      <Card title="Emergency contact">
        <Item label="Name" value={e.emergencyContactName} />
        <Item label="Relation" value={e.emergencyContactRelation} />
        <Item label="Phone" value={e.emergencyContactPhone} />
      </Card>

      <Card title="Bank and statutory">
        <Item label="Bank" value={e.bankName} />
        <Item label="Account number" value={<Secret value={e.bankAccountNumber} />} />
        <Item label="IFSC" value={e.bankIfsc} />
        <Item label="PAN" value={<Secret value={e.pan} />} />
        <Item label="UAN (PF)" value={<Secret value={e.uan} />} />
        <Item label="ESI number" value={<Secret value={e.esiNumber} />} />
      </Card>
    </div>
  )
}
