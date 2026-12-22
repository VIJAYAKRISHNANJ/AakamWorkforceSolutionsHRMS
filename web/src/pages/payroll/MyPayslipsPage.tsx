import { useEffect, useState } from 'react'
import { Download, Eye, Loader2, Wallet } from 'lucide-react'
import { ApiError, payrollApi, type MyPayslip } from '../../lib/api'
import { EmptyState, ErrorBanner } from '../../components/ui'
import { secondaryButton } from '../../components/styles'
import { MONTHS } from '../../lib/attendance'
import { rupees, saveBlob } from '../../lib/format'

/** Every finalized payslip of the signed-in employee, newest first, as PDFs. */
export function MyPayslipsPage() {
  const [items, setItems] = useState<MyPayslip[] | null>(null)
  const [notLinked, setNotLinked] = useState(false)
  const [busy, setBusy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    payrollApi
      .myPayslips()
      .then((p) => live && setItems(p))
      .catch((err) => {
        if (!live) return
        if (err instanceof ApiError && err.status === 404) setNotLinked(true)
        else setError(err instanceof Error ? err.message : 'Could not load payslips.')
      })
    return () => {
      live = false
    }
  }, [])

  async function open(p: MyPayslip, download: boolean) {
    setBusy(p.id + (download ? 'd' : 'v'))
    setError(null)
    // Open the tab first (phones block pop-ups opened after a wait), then point it at the PDF
    const tab = download ? null : window.open('', '_blank')
    try {
      const blob = await payrollApi.payslipPdf(p.id)
      if (download || !tab) saveBlob(blob, `payslip-${p.year}-${String(p.month).padStart(2, '0')}.pdf`)
      else tab.location.href = URL.createObjectURL(blob)
    } catch (err) {
      tab?.close()
      setError(err instanceof Error ? err.message : 'Could not open the payslip.')
    } finally {
      setBusy(null)
    }
  }

  return (
    <div className="mx-auto max-w-4xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Payroll</p>
        <h2 className="mt-1 text-2xl font-bold">My payslips</h2>
      </div>
      <ErrorBanner message={error} />
      {notLinked ? (
        <EmptyState>Your sign-in is not linked to an employee record yet. Ask HR to link it.</EmptyState>
      ) : !items ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : items.length === 0 ? (
        <EmptyState>No payslips yet. They appear here once payroll for a month is finalized.</EmptyState>
      ) : (
        <ul className="space-y-3">
          {items.map((p) => (
            <li key={p.id} className="border-line flex flex-wrap items-center gap-4 rounded-xl border bg-white p-4">
              <div className="bg-brand-50 text-brand-600 flex size-11 shrink-0 items-center justify-center rounded-xl">
                <Wallet className="size-5" />
              </div>
              <div className="min-w-0 flex-1">
                <div className="font-semibold">
                  {MONTHS[p.month - 1]} {p.year}
                </div>
                <div className="text-muted text-xs">
                  Gross {rupees(p.gross)} · Deductions {rupees(p.totalDeductions)} · {p.payableDays} paid days
                </div>
              </div>
              <div className="text-right">
                <div className="text-muted text-xs">Net pay</div>
                <div className="text-lg font-bold">{rupees(p.netPay)}</div>
              </div>
              <div className="flex gap-2">
                <button className={secondaryButton + ' px-3 py-1.5'} onClick={() => open(p, false)} disabled={busy !== null}>
                  {busy === p.id + 'v' ? <Loader2 className="size-4 animate-spin" /> : <Eye className="size-4" />} View
                </button>
                <button className={secondaryButton + ' px-3 py-1.5'} onClick={() => open(p, true)} disabled={busy !== null}>
                  {busy === p.id + 'd' ? <Loader2 className="size-4 animate-spin" /> : <Download className="size-4" />} Download
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
