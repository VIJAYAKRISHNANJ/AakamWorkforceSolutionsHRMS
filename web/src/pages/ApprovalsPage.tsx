import { useEffect, useState, type ReactNode } from 'react'
import { Check, Loader2, X } from 'lucide-react'
import { attendanceApi, leaveApi, type Correction, type LeaveRequest } from '../lib/api'
import { Badge, EmptyState, ErrorBanner, Modal } from '../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../components/styles'
import { hhmm } from '../lib/attendance'
import { formatDate, timeAgo } from '../lib/format'
import { leaveSpan } from '../lib/leave'

type Deciding = { kind: 'leave'; item: LeaveRequest; approve: boolean } | { kind: 'correction'; item: Correction; approve: boolean }

function Card(props: { name: string; code: string; when: string; requested: string; onDecide: (approve: boolean) => void; children: ReactNode }) {
  return (
    <li className="border-line rounded-xl border bg-white p-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="font-semibold">
            {props.name} <span className="text-muted text-xs font-normal">{props.code}</span>
          </div>
          <div className="text-sm">{props.when}</div>
          <div className="text-muted mt-1 text-xs">Requested {timeAgo(props.requested)}</div>
        </div>
        <div className="flex gap-2">
          <button className={secondaryButton + ' px-3 py-1.5'} onClick={() => props.onDecide(false)}>
            <X className="size-4" /> Reject
          </button>
          <button className={primaryButton + ' px-3 py-1.5'} onClick={() => props.onDecide(true)}>
            <Check className="size-4" /> Approve
          </button>
        </div>
      </div>
      {props.children}
    </li>
  )
}

/** Everything waiting for my decision: leave requests and attendance corrections of my team (all, for HR). */
export function ApprovalsPage() {
  const [leave, setLeave] = useState<LeaveRequest[] | null>(null)
  const [corrections, setCorrections] = useState<Correction[] | null>(null)
  const [deciding, setDeciding] = useState<Deciding | null>(null)
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    let live = true
    Promise.all([leaveApi.pending(), attendanceApi.pendingCorrections()])
      .then(([l, c]) => live && (setLeave(l), setCorrections(c), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load approvals.'))
    return () => {
      live = false
    }
  }, [version])

  async function decide() {
    if (!deciding) return
    setBusy(true)
    setError(null)
    try {
      if (deciding.kind === 'leave') await leaveApi.decide(deciding.item.id, deciding.approve, note)
      else await attendanceApi.decide(deciding.item.id, deciding.approve, note)
      setDeciding(null)
      setNote('')
      setVersion((v) => v + 1)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save the decision.')
      setDeciding(null)
    } finally {
      setBusy(false)
    }
  }

  const loading = !leave || !corrections
  const open = (d: Deciding) => {
    setNote('')
    setDeciding(d)
  }

  return (
    <div className="mx-auto max-w-4xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Overview</p>
        <h2 className="mt-1 text-2xl font-bold">My Approvals</h2>
      </div>
      <ErrorBanner message={error} />

      {loading ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : leave.length + corrections.length === 0 ? (
        <EmptyState>Nothing is waiting for you.</EmptyState>
      ) : (
        <div className="space-y-8">
          {leave.length > 0 && (
            <section>
              <h3 className="mb-3 font-semibold">Leave requests ({leave.length})</h3>
              <ul className="space-y-3">
                {leave.map((r) => (
                  <Card
                    key={r.id}
                    name={r.employeeName}
                    code={r.employeeCode}
                    when={leaveSpan(r)}
                    requested={r.requestedAtUtc}
                    onDecide={(approve) => open({ kind: 'leave', item: r, approve })}
                  >
                    <div className="mt-3 flex flex-wrap items-center gap-2 text-sm">
                      <Badge tone={r.isPaid ? 'brand' : 'red'}>{r.typeName}</Badge>
                      <span>
                        {r.days} working day{r.days === 1 ? '' : 's'}
                      </span>
                    </div>
                    <p className="mt-2 text-sm">“{r.reason}”</p>
                  </Card>
                ))}
              </ul>
            </section>
          )}

          {corrections.length > 0 && (
            <section>
              <h3 className="mb-3 font-semibold">Attendance corrections ({corrections.length})</h3>
              <ul className="space-y-3">
                {corrections.map((c) => (
                  <Card
                    key={c.id}
                    name={c.employeeName}
                    code={c.employeeCode}
                    when={formatDate(c.date)}
                    requested={c.requestedAtUtc}
                    onDecide={(approve) => open({ kind: 'correction', item: c, approve })}
                  >
                    <div className="mt-3 grid grid-cols-2 gap-3 rounded-lg bg-slate-50 p-3 text-sm sm:grid-cols-4">
                      <div>
                        <div className="text-muted text-xs">Recorded in</div>
                        {hhmm(c.currentCheckIn)}
                      </div>
                      <div>
                        <div className="text-muted text-xs">Recorded out</div>
                        {hhmm(c.currentCheckOut)}
                      </div>
                      <div>
                        <div className="text-muted text-xs">Asked in</div>
                        <span className="font-semibold">{c.checkIn ? hhmm(c.checkIn) : 'no change'}</span>
                      </div>
                      <div>
                        <div className="text-muted text-xs">Asked out</div>
                        <span className="font-semibold">{c.checkOut ? hhmm(c.checkOut) : 'no change'}</span>
                      </div>
                    </div>
                    <p className="mt-2 text-sm">“{c.reason}”</p>
                  </Card>
                ))}
              </ul>
            </section>
          )}
        </div>
      )}

      {deciding && (
        <Modal
          title={`${deciding.approve ? 'Approve' : 'Reject'} ${deciding.kind === 'leave' ? 'leave' : 'correction'}`}
          onClose={() => setDeciding(null)}
          footer={
            <>
              <button className={secondaryButton} onClick={() => setDeciding(null)}>
                Cancel
              </button>
              <button className={primaryButton} onClick={decide} disabled={busy || (!deciding.approve && !note.trim())}>
                {busy && <Loader2 className="size-4 animate-spin" />}
                {deciding.approve ? 'Approve' : 'Reject'}
              </button>
            </>
          }
        >
          <p className="mb-3 text-sm">
            {deciding.item.employeeName},{' '}
            {deciding.kind === 'leave' ? `${deciding.item.typeName}, ${leaveSpan(deciding.item)}` : formatDate(deciding.item.date)}.{' '}
            {deciding.approve ? '' : 'They will see your reason.'}
          </p>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="dec-note">
            Note {deciding.approve && <span className="text-muted font-normal">(optional)</span>}
          </label>
          <textarea id="dec-note" className={inputClass} rows={3} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
        </Modal>
      )}
    </div>
  )
}
