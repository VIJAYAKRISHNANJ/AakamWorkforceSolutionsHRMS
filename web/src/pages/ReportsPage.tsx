import { useEffect, useState, type ReactNode } from 'react'
import { CalendarCheck, Download, FileSpreadsheet, Loader2, Scale, Users, Wallet } from 'lucide-react'
import { attendanceApi, payrollApi, reportsApi, type PayrollRun } from '../lib/api'
import { useAuth } from '../auth/AuthContext'
import { ErrorBanner } from '../components/ui'
import { inputClass, primaryButton } from '../components/styles'
import { MONTHS } from '../lib/attendance'
import { saveBlob } from '../lib/format'

// Pickers keep their own width (inputClass stretches to full width)
const picker = inputClass.replace('w-full', '')

function Report(props: { icon: typeof Users; title: string; text: string; busy: boolean; onDownload: () => void; disabled?: boolean; children?: ReactNode }) {
  return (
    <section className="border-line flex flex-col rounded-xl border bg-white p-5">
      <div className="flex items-start gap-3">
        <div className="bg-brand-50 text-brand-600 flex size-10 shrink-0 items-center justify-center rounded-lg">
          <props.icon className="size-5" />
        </div>
        <div>
          <h3 className="font-semibold">{props.title}</h3>
          <p className="text-muted text-sm">{props.text}</p>
        </div>
      </div>
      <div className="mt-4 flex flex-1 flex-wrap items-end gap-3">
        {props.children}
        <button className={primaryButton + ' ml-auto'} onClick={props.onDownload} disabled={props.busy || props.disabled}>
          {props.busy ? <Loader2 className="size-4 animate-spin" /> : <Download className="size-4" />}
          Excel
        </button>
      </div>
    </section>
  )
}

/** Excel reports, each shown only to people allowed to see that data. */
export function ReportsPage() {
  const { user } = useAuth()
  const can = (p: string) => user?.permissions.includes(p) ?? false
  const [now] = useState(() => new Date())
  const [includeLeft, setIncludeLeft] = useState(false)
  const [month, setMonth] = useState(() => `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`)
  const [year, setYear] = useState(now.getFullYear())
  const [runs, setRuns] = useState<PayrollRun[]>([])
  const [runId, setRunId] = useState('')
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    if (!user?.permissions.includes('payroll.read')) return
    payrollApi
      .runs()
      .then((r) => {
        setRuns(r)
        setRunId(r[0]?.id ?? '')
      })
      .catch(() => setRuns([]))
  }, [user])

  async function download(kind: string, get: () => Promise<Blob>, name: string) {
    setBusy(kind)
    setError(null)
    try {
      saveBlob(await get(), name)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not download the report.')
    } finally {
      setBusy(null)
    }
  }

  const [y, m] = month.split('-').map(Number)
  const run = runs.find((r) => r.id === runId)

  return (
    <div className="mx-auto max-w-5xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Reports</p>
        <h2 className="mt-1 text-2xl font-bold">Reports</h2>
        <p className="text-muted mt-1 text-sm">Each report downloads as an Excel file. Downloads are recorded in the audit log.</p>
      </div>
      <ErrorBanner message={error} />
      <div className="grid gap-4 md:grid-cols-2">
        {can('employees.read') && (
          <Report
            icon={Users}
            title="Employee list"
            text="Everyone with job, contact, statutory and bank details."
            busy={busy === 'emp'}
            onDownload={() => download('emp', () => reportsApi.employees(includeLeft), `employees-${now.toLocaleDateString('en-CA')}.xlsx`)}
          >
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" className="accent-brand-500" checked={includeLeft} onChange={(e) => setIncludeLeft(e.target.checked)} />
              Include people who left
            </label>
          </Report>
        )}
        {can('attendance.read') && (
          <Report
            icon={CalendarCheck}
            title="Attendance register"
            text="Day-by-day codes for the month with present, absent, leave, late and payable days."
            busy={busy === 'att'}
            onDownload={() => download('att', () => attendanceApi.exportRegister(y, m), `attendance-${month}.xlsx`)}
          >
            <input type="month" className={picker + ' w-44'} value={month} onChange={(e) => setMonth(e.target.value)} aria-label="Month" />
          </Report>
        )}
        {can('leave.read') && (
          <Report
            icon={Scale}
            title="Leave balances"
            text="Allowed, used, waiting and left for every leave type and employee."
            busy={busy === 'lv'}
            onDownload={() => download('lv', () => reportsApi.leaveBalances(year), `leave-balances-${year}.xlsx`)}
          >
            <select className={picker + ' w-28'} value={year} onChange={(e) => setYear(Number(e.target.value))} aria-label="Year">
              {[now.getFullYear() + 1, now.getFullYear(), now.getFullYear() - 1, now.getFullYear() - 2].map((v) => (
                <option key={v}>{v}</option>
              ))}
            </select>
          </Report>
        )}
        {can('payroll.read') && (
          <Report
            icon={Wallet}
            title="Salary register"
            text="Earnings, deductions, net pay, employer PF / ESI and bank details for a payroll month."
            busy={busy === 'pay'}
            disabled={!run}
            onDownload={() =>
              run && download('pay', () => payrollApi.exportRun(run.id), `salary-register-${run.year}-${String(run.month).padStart(2, '0')}.xlsx`)
            }
          >
            {runs.length === 0 ? (
              <span className="text-muted text-sm">No payroll run yet.</span>
            ) : (
              <select className={picker + ' w-52'} value={runId} onChange={(e) => setRunId(e.target.value)} aria-label="Payroll month">
                {runs.map((r) => (
                  <option key={r.id} value={r.id}>
                    {MONTHS[r.month - 1]} {r.year} ({r.status.toLowerCase()})
                  </option>
                ))}
              </select>
            )}
          </Report>
        )}
      </div>
      {!['employees.read', 'attendance.read', 'leave.read', 'payroll.read'].some(can) && (
        <div className="text-muted mt-6 flex items-center gap-2 text-sm">
          <FileSpreadsheet className="size-4" /> Your role does not include any reports.
        </div>
      )}
    </div>
  )
}
