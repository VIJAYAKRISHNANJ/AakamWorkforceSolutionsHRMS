import { useEffect, useState, type FormEvent } from 'react'
import { History, Loader2, Pencil, Search } from 'lucide-react'
import { payrollApi, type EmployeeSalaryRow, type Salary, type SalaryInput } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatDate, rupees } from '../../lib/format'

const thisMonth = () => {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`
}

function SalaryForm(props: { row: EmployeeSalaryRow; onClose: () => void; onSaved: () => void }) {
  const base = props.row.upcoming ?? props.row.current
  const [month, setMonth] = useState(thisMonth)
  const [f, setF] = useState({
    basic: base?.basic ?? 0,
    hra: base?.hra ?? 0,
    specialAllowance: base?.specialAllowance ?? 0,
    otherAllowance: base?.otherAllowance ?? 0,
    monthlyTds: base?.monthlyTds ?? 0,
    pfApplicable: base?.pfApplicable ?? true,
    esiApplicable: base?.esiApplicable ?? true,
    ptApplicable: base?.ptApplicable ?? true,
    note: '',
  })
  const [history, setHistory] = useState<Salary[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    payrollApi
      .salaryHistory(props.row.employeeId)
      .then(setHistory)
      .catch(() => setHistory([]))
  }, [props.row.employeeId])

  const gross = f.basic + f.hra + f.specialAllowance + f.otherAllowance

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const input: SalaryInput = { ...f, employeeId: props.row.employeeId, effectiveFrom: `${month}-01`, note: f.note || null }
      await payrollApi.saveSalary(input)
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  const money = (key: 'basic' | 'hra' | 'specialAllowance' | 'otherAllowance' | 'monthlyTds', label: string) => (
    <div>
      <label className="mb-1.5 block text-sm font-medium" htmlFor={`s-${key}`}>
        {label}
      </label>
      <input
        id={`s-${key}`}
        type="number"
        min={0}
        step={1}
        className={inputClass}
        value={f[key]}
        onChange={(e) => setF({ ...f, [key]: Number(e.target.value) || 0 })}
      />
    </div>
  )
  const flag = (key: 'pfApplicable' | 'esiApplicable' | 'ptApplicable', label: string) => (
    <label className="flex items-center gap-2 text-sm">
      <input type="checkbox" className="accent-brand-500" checked={f[key]} onChange={(e) => setF({ ...f, [key]: e.target.checked })} />
      {label}
    </label>
  )

  return (
    <Modal
      title={`Salary · ${props.row.name}`}
      onClose={props.onClose}
      wide
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="salary-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save salary
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="salary-form" onSubmit={submit} className="space-y-4">
        <div className="w-48">
          <label className="mb-1.5 block text-sm font-medium" htmlFor="s-month">
            Applies from
          </label>
          <input id="s-month" type="month" className={inputClass} value={month} onChange={(e) => setMonth(e.target.value)} required />
        </div>
        <p className="text-muted text-xs">Monthly amounts in rupees. A new month adds a revision; the old salary stays in the history.</p>
        <div className="grid gap-4 sm:grid-cols-2">
          {money('basic', 'Basic')}
          {money('hra', 'House rent allowance')}
          {money('specialAllowance', 'Special allowance')}
          {money('otherAllowance', 'Other allowance')}
        </div>
        <div className="bg-brand-50 text-brand-700 rounded-lg px-3 py-2 text-sm">
          Monthly gross <strong>{rupees(gross)}</strong> · yearly {rupees(gross * 12)}
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          {money('monthlyTds', 'Income tax (TDS) per month')}
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="s-note">
              Note
            </label>
            <input id="s-note" className={inputClass} maxLength={300} value={f.note} onChange={(e) => setF({ ...f, note: e.target.value })} placeholder="e.g. annual increment" />
          </div>
        </div>
        <div className="flex flex-wrap gap-x-6 gap-y-2">
          {flag('pfApplicable', 'PF')}
          {flag('esiApplicable', 'ESI (only if gross is within the limit)')}
          {flag('ptApplicable', 'Professional tax')}
        </div>
      </form>

      <div className="border-line mt-6 border-t pt-4">
        <h4 className="mb-2 flex items-center gap-2 text-sm font-semibold">
          <History className="size-4" /> History
        </h4>
        {!history ? (
          <Loader2 className="text-muted size-4 animate-spin" />
        ) : history.length === 0 ? (
          <p className="text-muted text-sm">No salary set yet.</p>
        ) : (
          <ul className="divide-line divide-y text-sm">
            {history.map((h) => (
              <li key={h.id} className="flex flex-wrap justify-between gap-2 py-2">
                <span>From {formatDate(h.effectiveFrom).replace(/^\d+ /, '')}</span>
                <span className="font-medium">{rupees(h.monthlyGross)} / month</span>
                {h.note && <span className="text-muted w-full text-xs">{h.note}</span>}
              </li>
            ))}
          </ul>
        )}
      </div>
    </Modal>
  )
}

export function SalariesTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('payroll.manage') ?? false
  const [rows, setRows] = useState<EmployeeSalaryRow[] | null>(null)
  const [search, setSearch] = useState('')
  const [editing, setEditing] = useState<EmployeeSalaryRow | null>(null)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    payrollApi
      .salaries()
      .then((r) => live && (setRows(r), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load salaries.'))
    return () => {
      live = false
    }
  }, [version])

  const shown = rows?.filter((r) => `${r.name} ${r.employeeCode}`.toLowerCase().includes(search.trim().toLowerCase()))
  const missing = rows?.filter((r) => !r.current && !r.upcoming).length ?? 0

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative flex-1">
          <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
          <input className={inputClass + ' pl-9'} placeholder="Search name or code" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        {missing > 0 && <Badge tone="amber">{missing} without a salary</Badge>}
      </div>
      <ErrorBanner message={error} />
      {!shown ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : shown.length === 0 ? (
        <EmptyState>No employees match.</EmptyState>
      ) : (
        <div className="border-line overflow-x-auto rounded-xl border bg-white">
          <table className="w-full text-sm">
            <thead className="text-muted bg-slate-50 text-left text-xs uppercase">
              <tr>
                <th className="px-4 py-3 font-semibold">Employee</th>
                <th className="px-4 py-3 text-right font-semibold">Basic</th>
                <th className="px-4 py-3 text-right font-semibold">HRA</th>
                <th className="px-4 py-3 text-right font-semibold">Allowances</th>
                <th className="px-4 py-3 text-right font-semibold">Gross / month</th>
                <th className="px-4 py-3 font-semibold">Since</th>
                {canManage && <th className="px-4 py-3" />}
              </tr>
            </thead>
            <tbody className="divide-line divide-y">
              {shown.map((r) => {
                const s = r.current
                return (
                  <tr key={r.employeeId}>
                    <td className="px-4 py-2">
                      <div className="font-medium">{r.name}</div>
                      <div className="text-muted text-xs">
                        {r.employeeCode}
                        {r.designation && ` · ${r.designation}`}
                      </div>
                    </td>
                    {s ? (
                      <>
                        <td className="px-4 py-2 text-right">{rupees(s.basic)}</td>
                        <td className="px-4 py-2 text-right">{rupees(s.hra)}</td>
                        <td className="px-4 py-2 text-right">{rupees(s.specialAllowance + s.otherAllowance)}</td>
                        <td className="px-4 py-2 text-right font-semibold">{rupees(s.monthlyGross)}</td>
                        <td className="text-muted px-4 py-2 text-xs">
                          {formatDate(s.effectiveFrom).replace(/^\d+ /, '')}
                          {r.upcoming && <div className="text-brand-600">new from {formatDate(r.upcoming.effectiveFrom).replace(/^\d+ /, '')}</div>}
                        </td>
                      </>
                    ) : (
                      <td colSpan={5} className="px-4 py-2">
                        {r.upcoming ? (
                          <span className="text-brand-600 text-xs">
                            {rupees(r.upcoming.monthlyGross)} from {formatDate(r.upcoming.effectiveFrom).replace(/^\d+ /, '')}
                          </span>
                        ) : (
                          <Badge tone="amber">No salary set</Badge>
                        )}
                      </td>
                    )}
                    {canManage && (
                      <td className="px-4 py-2 text-right">
                        <button className={secondaryButton + ' px-2.5 py-1.5'} onClick={() => setEditing(r)} aria-label={`Edit salary of ${r.name}`}>
                          <Pencil className="size-4" />
                        </button>
                      </td>
                    )}
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
      {editing && (
        <SalaryForm
          row={editing}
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
