import { useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { ArrowLeft, CheckCircle2, Download, Eye, Loader2, Pencil, Play, RefreshCw, Trash2 } from 'lucide-react'
import { payrollApi, type Payslip, type PayrollRun, type PayrollRunDetail } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { MONTHS } from '../../lib/attendance'
import { formatDateTime, rupees, saveBlob } from '../../lib/format'

const monthName = (r: { year: number; month: number }) => `${MONTHS[r.month - 1]} ${r.year}`

function lastMonth() {
  const d = new Date()
  d.setDate(1)
  d.setMonth(d.getMonth() - 1)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`
}

/** All payroll runs, and starting a new one. */
export function RunsTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('payroll.manage') ?? false
  const navigate = useNavigate()
  const [runs, setRuns] = useState<PayrollRun[] | null>(null)
  const [month, setMonth] = useState(lastMonth)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    payrollApi
      .runs()
      .then((r) => live && setRuns(r))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load payroll.'))
    return () => {
      live = false
    }
  }, [])

  async function start(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const [y, m] = month.split('-').map(Number)
      const detail = await payrollApi.createRun(y, m)
      navigate(`/payroll/runs/${detail.run.id}`)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not start payroll.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="space-y-5">
      {canManage && (
        <form onSubmit={start} className="border-line flex flex-wrap items-end gap-3 rounded-xl border bg-white p-5">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="run-month">
              Run payroll for
            </label>
            <input id="run-month" type="month" className={inputClass} value={month} onChange={(e) => setMonth(e.target.value)} required />
          </div>
          <button className={primaryButton} disabled={busy}>
            {busy ? <Loader2 className="size-4 animate-spin" /> : <Play className="size-4" />}
            Start payroll
          </button>
          <p className="text-muted w-full text-xs">
            Lock that month's attendance first (Attendance → Register → Lock month). Paid days and loss of pay come from attendance and leave.
          </p>
        </form>
      )}
      <ErrorBanner message={error} />
      {!runs ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : runs.length === 0 ? (
        <EmptyState>No payroll yet.</EmptyState>
      ) : (
        <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
          {runs.map((r) => (
            <li key={r.id}>
              <Link to={`/payroll/runs/${r.id}`} className="border-line hover:border-brand-500 block rounded-xl border bg-white p-4 transition">
                <div className="flex items-center justify-between gap-2">
                  <span className="font-semibold">{monthName(r)}</span>
                  <Badge tone={r.status === 'Finalized' ? 'green' : 'amber'}>{r.status}</Badge>
                </div>
                <div className="mt-2 text-2xl font-bold">{rupees(r.totalNet)}</div>
                <div className="text-muted text-xs">
                  net pay · {r.employees} employee{r.employees === 1 ? '' : 's'} · gross {rupees(r.totalGross)}
                </div>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function AdjustForm(props: { runId: string; slip: Payslip; onClose: () => void; onSaved: () => void }) {
  const { slip } = props
  const [extra, setExtra] = useState(slip.extraEarnings)
  const [other, setOther] = useState(slip.otherDeductions)
  const [tds, setTds] = useState<string>(slip.tdsOverridden ? String(slip.tds) : '')
  const [note, setNote] = useState(slip.note ?? '')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await payrollApi.adjust(props.runId, slip.id, { extraEarnings: extra, otherDeductions: other, tds: tds === '' ? null : Number(tds), note })
      props.onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={`Adjust · ${slip.employeeName}`}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="adjust-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="adjust-form" onSubmit={submit} className="space-y-4">
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="a-extra">
              Additional earnings
            </label>
            <input id="a-extra" type="number" min={0} className={inputClass} value={extra} onChange={(e) => setExtra(Number(e.target.value) || 0)} />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="a-other">
              Other deductions
            </label>
            <input id="a-other" type="number" min={0} className={inputClass} value={other} onChange={(e) => setOther(Number(e.target.value) || 0)} />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="a-tds">
              TDS this month
            </label>
            <input id="a-tds" type="number" min={0} className={inputClass} value={tds} placeholder="from salary" onChange={(e) => setTds(e.target.value)} />
          </div>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="a-note">
            Note on the payslip
          </label>
          <input id="a-note" className={inputClass} maxLength={300} value={note} onChange={(e) => setNote(e.target.value)} placeholder="e.g. Diwali bonus, advance recovery" />
        </div>
      </form>
    </Modal>
  )
}

/** One month's payroll: totals, payslips, adjustments and finalizing. */
export function RunDetailPage() {
  const { id } = useParams()
  const { user } = useAuth()
  const canManage = user?.permissions.includes('payroll.manage') ?? false
  const navigate = useNavigate()
  const [data, setData] = useState<PayrollRunDetail | null>(null)
  const [adjusting, setAdjusting] = useState<Payslip | null>(null)
  const [confirm, setConfirm] = useState<'finalize' | 'delete' | null>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    payrollApi
      .run(id!)
      .then((d) => live && (setData(d), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the payroll.'))
    return () => {
      live = false
    }
  }, [id, version])

  async function act(kind: string, action: () => Promise<unknown>) {
    setBusy(kind)
    setError(null)
    try {
      await action()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Action failed.')
    } finally {
      setBusy(null)
      setConfirm(null)
    }
  }

  const reload = () => setVersion((v) => v + 1)
  const run = data?.run
  const draft = run?.status === 'Draft'

  return (
    <div className="mx-auto max-w-7xl space-y-5 p-4 lg:p-8">
      <Link to="/payroll/runs" className="text-muted hover:text-ink inline-flex items-center gap-1 text-sm">
        <ArrowLeft className="size-4" /> All payroll
      </Link>
      <ErrorBanner message={error} />
      {!data || !run ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h2 className="flex items-center gap-2 text-2xl font-bold">
                Payroll {monthName(run)} <Badge tone={draft ? 'amber' : 'green'}>{run.status}</Badge>
              </h2>
              <p className="text-muted text-sm">
                {run.finalizedAtUtc
                  ? `Finalized ${formatDateTime(run.finalizedAtUtc)}${run.finalizedByName ? ` by ${run.finalizedByName}` : ''}. Payslips are visible to staff.`
                  : `Calculated ${formatDateTime(run.calculatedAtUtc)}. Staff see payslips only after you finalize.`}
              </p>
            </div>
            <div className="flex flex-wrap gap-2">
              {canManage && draft && (
                <>
                  <button className={secondaryButton} onClick={() => act('recalc', async () => setData(await payrollApi.recalculate(run.id)))} disabled={busy !== null}>
                    {busy === 'recalc' ? <Loader2 className="size-4 animate-spin" /> : <RefreshCw className="size-4" />} Recalculate
                  </button>
                  <button className={secondaryButton} onClick={() => setConfirm('delete')} disabled={busy !== null}>
                    <Trash2 className="size-4" /> Delete
                  </button>
                </>
              )}
              <button
                className={secondaryButton}
                onClick={() => act('export', async () => saveBlob(await payrollApi.exportRun(run.id), `salary-register-${run.year}-${String(run.month).padStart(2, '0')}.xlsx`))}
                disabled={busy !== null}
              >
                {busy === 'export' ? <Loader2 className="size-4 animate-spin" /> : <Download className="size-4" />} Salary register
              </button>
              {canManage && draft && (
                <button className={primaryButton} onClick={() => setConfirm('finalize')} disabled={busy !== null || data.payslips.length === 0}>
                  <CheckCircle2 className="size-4" /> Finalize
                </button>
              )}
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            {[
              ['Employees', String(run.employees)],
              ['Gross', rupees(run.totalGross)],
              ['Deductions', rupees(run.totalDeductions)],
              ['Net pay', rupees(run.totalNet)],
            ].map(([label, value]) => (
              <div key={label} className="border-line rounded-xl border bg-white px-4 py-3">
                <div className="text-muted text-xs">{label}</div>
                <div className="text-xl font-bold">{value}</div>
              </div>
            ))}
          </div>

          {draft && data.missingSalary.length > 0 && (
            <div className="rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-800">
              No salary set for: {data.missingSalary.map((m) => `${m.name} (${m.employeeCode})`).join(', ')}. Set it under Salaries, then
              Recalculate.
            </div>
          )}

          {data.payslips.length === 0 ? (
            <EmptyState>No payslips. Set salaries first, then Recalculate.</EmptyState>
          ) : (
            <div className="border-line overflow-x-auto rounded-xl border bg-white">
              <table className="w-full text-sm">
                <thead className="text-muted bg-slate-50 text-left text-xs uppercase">
                  <tr>
                    <th className="px-4 py-3 font-semibold">Employee</th>
                    <th className="px-3 py-3 text-right font-semibold">Paid days</th>
                    <th className="px-3 py-3 text-right font-semibold">LOP</th>
                    <th className="px-3 py-3 text-right font-semibold">Gross</th>
                    <th className="px-3 py-3 text-right font-semibold">PF</th>
                    <th className="px-3 py-3 text-right font-semibold">ESI</th>
                    <th className="px-3 py-3 text-right font-semibold">PT</th>
                    <th className="px-3 py-3 text-right font-semibold">TDS</th>
                    <th className="px-3 py-3 text-right font-semibold">Other</th>
                    <th className="px-3 py-3 text-right font-semibold">Net pay</th>
                    <th className="px-3 py-3" />
                  </tr>
                </thead>
                <tbody className="divide-line divide-y">
                  {data.payslips.map((p) => (
                    <tr key={p.id}>
                      <td className="px-4 py-2">
                        <div className="font-medium">{p.employeeName}</div>
                        <div className="text-muted text-xs">
                          {p.employeeCode}
                          {p.note && ` · ${p.note}`}
                        </div>
                      </td>
                      <td className="px-3 py-2 text-right">
                        {p.payableDays} / {p.daysInMonth}
                      </td>
                      <td className={'px-3 py-2 text-right ' + (p.lopDays > 0 ? 'text-red-700' : '')}>{p.lopDays}</td>
                      <td className="px-3 py-2 text-right">
                        {rupees(p.gross)}
                        {p.extraEarnings > 0 && <div className="text-xs text-emerald-700">+{rupees(p.extraEarnings)}</div>}
                      </td>
                      <td className="px-3 py-2 text-right">{rupees(p.pfEmployee)}</td>
                      <td className="px-3 py-2 text-right">{rupees(p.esiEmployee)}</td>
                      <td className="px-3 py-2 text-right">{rupees(p.professionalTax)}</td>
                      <td className="px-3 py-2 text-right">{rupees(p.tds)}</td>
                      <td className="px-3 py-2 text-right">{rupees(p.otherDeductions)}</td>
                      <td className="px-3 py-2 text-right font-semibold">{rupees(p.netPay)}</td>
                      <td className="px-3 py-2">
                        <div className="flex justify-end gap-1">
                          <button
                            className={secondaryButton + ' px-2 py-1'}
                            aria-label={`Payslip of ${p.employeeName}`}
                            onClick={() => act('pdf' + p.id, async () => saveBlob(await payrollApi.payslipPdf(p.id), `payslip-${p.employeeCode}-${run.year}-${String(run.month).padStart(2, '0')}.pdf`))}
                            disabled={busy !== null}
                          >
                            {busy === 'pdf' + p.id ? <Loader2 className="size-4 animate-spin" /> : <Eye className="size-4" />}
                          </button>
                          {canManage && draft && (
                            <button className={secondaryButton + ' px-2 py-1'} onClick={() => setAdjusting(p)} aria-label={`Adjust ${p.employeeName}`}>
                              <Pencil className="size-4" />
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}

      {adjusting && data && (
        <AdjustForm
          runId={data.run.id}
          slip={adjusting}
          onClose={() => setAdjusting(null)}
          onSaved={() => {
            setAdjusting(null)
            reload()
          }}
        />
      )}
      {confirm && run && (
        <Modal
          title={confirm === 'finalize' ? 'Finalize payroll' : 'Delete draft payroll'}
          onClose={() => setConfirm(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setConfirm(null)}>
                Cancel
              </button>
              <button
                className={primaryButton}
                disabled={busy !== null}
                onClick={() =>
                  confirm === 'finalize'
                    ? act('finalize', async () => setData(await payrollApi.finalize(run.id)))
                    : act('delete', async () => {
                        await payrollApi.deleteRun(run.id)
                        navigate('/payroll/runs')
                      })
                }
              >
                {busy && <Loader2 className="size-4 animate-spin" />}
                {confirm === 'finalize' ? 'Finalize' : 'Delete'}
              </button>
            </>
          }
        >
          <p className="text-sm">
            {confirm === 'finalize'
              ? `Finalizing ${monthName(run)} fixes every payslip (${rupees(run.totalNet)} net pay) and lets staff see and download them. It cannot be undone, and the month's attendance stays locked.`
              : `Delete the draft payroll for ${monthName(run)}? You can start it again; adjustments made on it are lost.`}
          </p>
        </Modal>
      )}
    </div>
  )
}
