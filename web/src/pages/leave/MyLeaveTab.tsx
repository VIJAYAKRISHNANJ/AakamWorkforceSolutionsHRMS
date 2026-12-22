import { useEffect, useState, type FormEvent } from 'react'
import { CalendarPlus, Loader2, X } from 'lucide-react'
import { ApiError, leaveApi, type LeaveBalance, type LeaveRequest, type LeaveType } from '../../lib/api'
import { EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatDate } from '../../lib/format'
import { LeaveStatusBadge } from './leaveUi'
import { leaveSpan } from '../../lib/leave'

const todayIso = () => new Date().toLocaleDateString('en-CA') // yyyy-mm-dd in local time

function ApplyForm(props: { types: LeaveType[]; balances: LeaveBalance[]; onClose: () => void; onDone: () => void }) {
  const [typeId, setTypeId] = useState(props.types[0]?.id ?? '')
  const [from, setFrom] = useState(todayIso)
  const [to, setTo] = useState(todayIso)
  const [halfDay, setHalfDay] = useState(false)
  const [reason, setReason] = useState('')
  const [preview, setPreview] = useState<{ days: number; holidays: { date: string; name: string }[] } | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const type = props.types.find((t) => t.id === typeId)
  const balance = props.balances.find((b) => b.leaveTypeId === typeId)
  const single = from === to
  const half = halfDay && single && !!type?.allowHalfDay

  // Working days in the range, worked out by the server (weekly offs and holidays are skipped)
  useEffect(() => {
    if (!from || !to || to < from) return
    let live = true
    const t = setTimeout(() => {
      leaveApi
        .preview(from, to, half)
        .then((p) => live && setPreview(p))
        .catch(() => live && setPreview(null))
    }, 200)
    return () => {
      live = false
      clearTimeout(t)
    }
  }, [from, to, half])

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await leaveApi.apply({ leaveTypeId: typeId, fromDate: from, toDate: to, halfDay: half, reason })
      props.onDone()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not apply.')
    } finally {
      setBusy(false)
    }
  }

  const shortfall = balance?.available != null && preview != null && preview.days > balance.available

  return (
    <Modal
      title="Apply for leave"
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="leave-form" disabled={busy || !typeId || to < from}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Apply
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="leave-form" onSubmit={submit} className="space-y-4">
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="lv-type">
            Leave type
          </label>
          <select id="lv-type" className={inputClass} value={typeId} onChange={(e) => setTypeId(e.target.value)}>
            {props.types.map((t) => {
              const b = props.balances.find((x) => x.leaveTypeId === t.id)
              return (
                <option key={t.id} value={t.id}>
                  {t.name} ({t.code}){b?.available != null ? ` — ${b.available} left` : t.isPaid ? '' : ' — unpaid'}
                </option>
              )
            })}
          </select>
        </div>
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="lv-from">
              From
            </label>
            <input
              id="lv-from"
              type="date"
              className={inputClass}
              value={from}
              onChange={(e) => {
                setFrom(e.target.value)
                if (e.target.value > to) setTo(e.target.value)
              }}
              required
            />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="lv-to">
              To
            </label>
            <input id="lv-to" type="date" className={inputClass} value={to} min={from} onChange={(e) => setTo(e.target.value)} required />
          </div>
        </div>
        {single && type?.allowHalfDay && (
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" className="accent-brand-500" checked={halfDay} onChange={(e) => setHalfDay(e.target.checked)} />
            Half day only
          </label>
        )}
        {preview && to >= from && (
          <div className={'rounded-lg px-3 py-2 text-sm ' + (shortfall ? 'bg-red-50 text-red-700' : 'bg-brand-50 text-brand-700')}>
            <strong>{preview.days}</strong> working day{preview.days === 1 ? '' : 's'}
            {preview.holidays.length > 0 && ` (holidays skipped: ${preview.holidays.map((h) => h.name).join(', ')})`}
            {shortfall && ` — only ${balance!.available} ${type!.code} left. Use Loss of pay for the rest.`}
          </div>
        )}
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="lv-reason">
            Reason
          </label>
          <textarea id="lv-reason" className={inputClass} rows={3} maxLength={500} required value={reason} onChange={(e) => setReason(e.target.value)} />
        </div>
      </form>
    </Modal>
  )
}

export function MyLeaveTab() {
  const [year] = useState(() => new Date().getFullYear())
  const [today] = useState(todayIso)
  const [types, setTypes] = useState<LeaveType[]>([])
  const [balances, setBalances] = useState<LeaveBalance[] | null>(null)
  const [requests, setRequests] = useState<LeaveRequest[]>([])
  const [notLinked, setNotLinked] = useState(false)
  const [applying, setApplying] = useState(false)
  const [cancelling, setCancelling] = useState<LeaveRequest | null>(null)
  const [busy, setBusy] = useState(false)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    Promise.all([leaveApi.types(), leaveApi.myBalances(year), leaveApi.mine()])
      .then(([t, b, r]) => live && (setTypes(t), setBalances(b), setRequests(r), setError(null)))
      .catch((err) => {
        if (!live) return
        if (err instanceof ApiError && err.status === 404) setNotLinked(true)
        else setError(err instanceof Error ? err.message : 'Could not load leave.')
      })
    return () => {
      live = false
    }
  }, [year, version])

  async function cancel(r: LeaveRequest) {
    setBusy(true)
    try {
      await leaveApi.cancel(r.id)
      setCancelling(null)
      setVersion((v) => v + 1)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not cancel.')
      setCancelling(null)
    } finally {
      setBusy(false)
    }
  }

  if (notLinked)
    return (
      <div className="border-line rounded-xl border bg-white p-5 text-sm">
        Your sign-in is not linked to an employee record yet, so you cannot apply for leave. Ask HR to link it under Employees.
      </div>
    )

  const canCancel = (r: LeaveRequest) => r.status === 'Pending' || (r.status === 'Approved' && r.fromDate > today)

  return (
    <div className="space-y-5">
      <ErrorBanner message={error} />
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="font-semibold">My balance {year}</h3>
        <button className={primaryButton} onClick={() => setApplying(true)} disabled={!balances || types.length === 0}>
          <CalendarPlus className="size-4" /> Apply for leave
        </button>
      </div>

      {!balances ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : (
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
          {balances.map((b) => (
            <div key={b.leaveTypeId} className="border-line rounded-xl border bg-white p-4">
              <div className="text-muted text-xs">{b.name}</div>
              {b.isPaid ? (
                <>
                  <div className="mt-1 text-2xl font-bold">
                    {b.available}
                    <span className="text-muted text-sm font-normal"> / {b.allocated}</span>
                  </div>
                  <div className="text-muted text-xs">
                    used {b.used}
                    {b.pending > 0 && ` · ${b.pending} waiting`}
                  </div>
                </>
              ) : (
                <>
                  <div className="mt-1 text-2xl font-bold">{b.used}</div>
                  <div className="text-muted text-xs">days taken (unpaid)</div>
                </>
              )}
            </div>
          ))}
        </div>
      )}

      <section className="border-line rounded-xl border bg-white p-5">
        <h3 className="mb-3 font-semibold">My requests</h3>
        {requests.length === 0 ? (
          <EmptyState>No leave requests yet.</EmptyState>
        ) : (
          <ul className="divide-line divide-y">
            {requests.map((r) => (
              <li key={r.id} className="flex flex-wrap items-start gap-3 py-3 text-sm">
                <div className="min-w-0 flex-1">
                  <div className="font-medium">
                    {r.typeName} · {leaveSpan(r)} <span className="text-muted font-normal">({r.days} day{r.days === 1 ? '' : 's'})</span>
                  </div>
                  <div className="text-muted text-xs">{r.reason}</div>
                  {r.decisionNote && (
                    <div className="text-xs italic">
                      “{r.decisionNote}”{r.decidedByName && ` — ${r.decidedByName}`}
                    </div>
                  )}
                </div>
                <LeaveStatusBadge status={r.status} />
                {canCancel(r) && (
                  <button className={secondaryButton + ' px-2 py-1 text-xs'} onClick={() => setCancelling(r)}>
                    <X className="size-3.5" /> Cancel
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>

      {applying && balances && (
        <ApplyForm
          types={types}
          balances={balances}
          onClose={() => setApplying(false)}
          onDone={() => {
            setApplying(false)
            setVersion((v) => v + 1)
          }}
        />
      )}
      {cancelling && (
        <Modal
          title="Cancel leave"
          onClose={() => setCancelling(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setCancelling(null)}>
                Keep it
              </button>
              <button className={primaryButton} onClick={() => cancel(cancelling)} disabled={busy}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                Cancel leave
              </button>
            </>
          }
        >
          <p className="text-sm">
            Cancel {cancelling.typeName} for {leaveSpan(cancelling)} ({formatDate(cancelling.fromDate)})? The days go back to your balance.
          </p>
        </Modal>
      )}
    </div>
  )
}
