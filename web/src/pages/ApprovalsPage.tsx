import { useEffect, useState } from 'react'
import { Check, Loader2, X } from 'lucide-react'
import { attendanceApi, type Correction } from '../lib/api'
import { EmptyState, ErrorBanner, Modal } from '../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../components/styles'
import { hhmm } from '../lib/attendance'
import { formatDate, timeAgo } from '../lib/format'

/** Everything waiting for my decision. Step 4: attendance corrections; Step 5 adds leave requests. */
export function ApprovalsPage() {
  const [items, setItems] = useState<Correction[] | null>(null)
  const [deciding, setDeciding] = useState<{ c: Correction; approve: boolean } | null>(null)
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    let live = true
    attendanceApi
      .pendingCorrections()
      .then((p) => live && (setItems(p), setError(null)))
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
      await attendanceApi.decide(deciding.c.id, deciding.approve, note)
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

  return (
    <div className="mx-auto max-w-4xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Overview</p>
        <h2 className="mt-1 text-2xl font-bold">My Approvals</h2>
      </div>
      <ErrorBanner message={error} />

      <h3 className="mb-3 font-semibold">Attendance corrections</h3>
      {!items ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : items.length === 0 ? (
        <EmptyState>Nothing is waiting for you.</EmptyState>
      ) : (
        <ul className="space-y-3">
          {items.map((c) => (
            <li key={c.id} className="border-line rounded-xl border bg-white p-4">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <div className="font-semibold">
                    {c.employeeName} <span className="text-muted text-xs font-normal">{c.employeeCode}</span>
                  </div>
                  <div className="text-sm">{formatDate(c.date)}</div>
                  <div className="text-muted mt-1 text-xs">Requested {timeAgo(c.requestedAtUtc)}</div>
                </div>
                <div className="flex gap-2">
                  <button className={secondaryButton + ' px-3 py-1.5'} onClick={() => (setNote(''), setDeciding({ c, approve: false }))}>
                    <X className="size-4" /> Reject
                  </button>
                  <button className={primaryButton + ' px-3 py-1.5'} onClick={() => (setNote(''), setDeciding({ c, approve: true }))}>
                    <Check className="size-4" /> Approve
                  </button>
                </div>
              </div>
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
            </li>
          ))}
        </ul>
      )}

      {deciding && (
        <Modal
          title={deciding.approve ? 'Approve correction' : 'Reject correction'}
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
            {deciding.c.employeeName}, {formatDate(deciding.c.date)}.{' '}
            {deciding.approve ? 'The new times replace the recorded ones.' : 'They will see your reason.'}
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
