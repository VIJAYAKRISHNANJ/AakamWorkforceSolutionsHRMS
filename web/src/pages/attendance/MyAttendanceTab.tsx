import { useEffect, useState, type FormEvent } from 'react'
import { ChevronLeft, ChevronRight, Loader2, Lock, PencilLine, X } from 'lucide-react'
import { attendanceApi, type AttendanceMonth, type Correction, type DayResult } from '../../lib/api'
import { Badge, EmptyState, ErrorBanner, Modal } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { hhmm, hours, MONTHS, shiftMonth, STATUS } from '../../lib/attendance'
import { formatDate } from '../../lib/format'
import { TodayCard } from './TodayCard'

const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun']

function CorrectionForm(props: { day: DayResult; onClose: () => void; onSent: () => void }) {
  const { day } = props
  const [checkIn, setCheckIn] = useState(day.checkIn?.slice(0, 5) ?? '')
  const [checkOut, setCheckOut] = useState(day.checkOut?.slice(0, 5) ?? '')
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await attendanceApi.requestCorrection({
        date: day.date,
        // Only send what changes; an unchanged time keeps the recorded punch
        checkIn: checkIn && checkIn !== day.checkIn?.slice(0, 5) ? checkIn : null,
        checkOut: checkOut && checkOut !== day.checkOut?.slice(0, 5) ? checkOut : null,
        reason,
      })
      props.onSent()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not send.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={`Correct ${formatDate(day.date)}`}
      onClose={props.onClose}
      footer={
        <>
          <button className={secondaryButton} onClick={props.onClose} type="button">
            Cancel
          </button>
          <button className={primaryButton} form="corr-form" disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Send to manager
          </button>
        </>
      }
    >
      <ErrorBanner message={error} />
      <form id="corr-form" onSubmit={submit} className="space-y-4">
        <p className="text-muted text-sm">
          Recorded: in {hhmm(day.checkIn)}, out {hhmm(day.checkOut)}. Enter the correct times; your manager (or HR) approves them.
        </p>
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="c-in">
              Check in
            </label>
            <input id="c-in" type="time" className={inputClass} value={checkIn} onChange={(e) => setCheckIn(e.target.value)} />
          </div>
          <div>
            <label className="mb-1.5 block text-sm font-medium" htmlFor="c-out">
              Check out
            </label>
            <input id="c-out" type="time" className={inputClass} value={checkOut} onChange={(e) => setCheckOut(e.target.value)} />
          </div>
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="c-reason">
            Reason
          </label>
          <textarea
            id="c-reason"
            className={inputClass}
            rows={3}
            maxLength={500}
            required
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            placeholder="e.g. Forgot to check out, left at 6:45 pm"
          />
        </div>
      </form>
    </Modal>
  )
}

function Tile({ label, value, tone = '' }: { label: string; value: string | number; tone?: string }) {
  return (
    <div className="border-line rounded-xl border bg-white px-4 py-3">
      <div className="text-muted text-xs">{label}</div>
      <div className={'text-xl font-bold ' + tone}>{value}</div>
    </div>
  )
}

export function MyAttendanceTab() {
  const [ym, setYm] = useState(() => ({ year: new Date().getFullYear(), month: new Date().getMonth() + 1 }))
  const [data, setData] = useState<AttendanceMonth | null>(null)
  const [corrections, setCorrections] = useState<Correction[]>([])
  const [selected, setSelected] = useState<DayResult | null>(null)
  const [correcting, setCorrecting] = useState<DayResult | null>(null)
  const [version, setVersion] = useState(0)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    Promise.all([attendanceApi.myMonth(ym.year, ym.month), attendanceApi.myCorrections()])
      .then(([m, c]) => live && (setData(m), setCorrections(c), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load attendance.'))
    return () => {
      live = false
    }
  }, [ym, version])

  const reload = () => setVersion((v) => v + 1)
  const pendingDates = new Set(corrections.filter((c) => c.status === 'Pending').map((c) => c.date))
  const leadingBlanks = data ? (new Date(ym.year, ym.month - 1, 1).getDay() + 6) % 7 : 0
  const canCorrect = (d: DayResult) =>
    !data?.locked && !pendingDates.has(d.date) && !['Upcoming', 'NotEmployed', 'NotCheckedIn', 'Leave', 'UnpaidLeave'].includes(d.status)

  async function cancel(c: Correction) {
    try {
      await attendanceApi.cancelCorrection(c.id)
      reload()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not cancel.')
    }
  }

  return (
    <div className="space-y-5">
      <TodayCard onChanged={reload} />
      <ErrorBanner message={error} />

      <div className="flex flex-wrap items-center gap-2">
        <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, -1))} aria-label="Previous month">
          <ChevronLeft className="size-4" />
        </button>
        <span className="w-40 text-center text-lg font-semibold">
          {MONTHS[ym.month - 1]} {ym.year}
        </span>
        <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, 1))} aria-label="Next month">
          <ChevronRight className="size-4" />
        </button>
        {data?.locked && (
          <Badge>
            <Lock className="mr-1 size-3" /> Locked
          </Badge>
        )}
      </div>

      {!data ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : (
        <>
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4 lg:grid-cols-7">
            <Tile label="Present" value={data.summary.present} tone="text-emerald-700" />
            <Tile label="Half days" value={data.summary.halfDays} tone="text-orange-700" />
            <Tile label="Absent" value={data.summary.absent} tone="text-red-700" />
            <Tile label="Missed check-out" value={data.summary.missedPunches} tone="text-amber-700" />
            <Tile label="Leave" value={data.summary.paidLeave + data.summary.unpaidLeave} tone="text-sky-700" />
            <Tile label="Late" value={data.summary.late} />
            <Tile label="Hours worked" value={hours(data.summary.workedMinutes)} />
          </div>

          <section className="border-line rounded-xl border bg-white p-3 sm:p-5">
            <div className="text-muted mb-2 grid grid-cols-7 gap-1 text-center text-xs font-medium">
              {WEEKDAYS.map((w) => (
                <div key={w}>{w}</div>
              ))}
            </div>
            <div className="grid grid-cols-7 gap-1">
              {Array.from({ length: leadingBlanks }, (_, i) => (
                <div key={`b${i}`} />
              ))}
              {data.days.map((d) => (
                <button
                  key={d.date}
                  onClick={() => setSelected(d)}
                  className={
                    'flex aspect-square flex-col items-center justify-center rounded-lg text-xs transition hover:ring-2 hover:ring-brand-200 sm:aspect-auto sm:h-16 ' +
                    STATUS[d.status].cell
                  }
                  aria-label={`${formatDate(d.date)}: ${STATUS[d.status].label || 'no record'}`}
                >
                  <span className="font-semibold">{Number(d.date.slice(8))}</span>
                  <span className="text-[10px] leading-tight">
                    {d.code}
                    {d.late && '•'}
                  </span>
                  {pendingDates.has(d.date) && <span className="text-[9px] text-amber-700">pending</span>}
                </button>
              ))}
            </div>
            <p className="text-muted mt-3 text-xs">P present · HD half day · A absent · MP missed check-out · CL/SL… leave · LOP unpaid · ½ half-day leave · H holiday · WO weekly off · • late. Tap a day for details.</p>
          </section>
        </>
      )}

      <section className="border-line rounded-xl border bg-white p-5">
        <h3 className="mb-3 font-semibold">My correction requests</h3>
        {corrections.length === 0 ? (
          <EmptyState>None yet. Tap a day in the calendar to request a correction.</EmptyState>
        ) : (
          <ul className="divide-line divide-y">
            {corrections.map((c) => (
              <li key={c.id} className="flex flex-wrap items-start gap-3 py-3 text-sm">
                <div className="min-w-0 flex-1">
                  <div className="font-medium">
                    {formatDate(c.date)} · in {hhmm(c.checkIn ?? c.currentCheckIn)}, out {hhmm(c.checkOut ?? c.currentCheckOut)}
                  </div>
                  <div className="text-muted text-xs">{c.reason}</div>
                  {c.decisionNote && <div className="text-xs italic">“{c.decisionNote}”{c.decidedByName && ` — ${c.decidedByName}`}</div>}
                </div>
                <Badge tone={c.status === 'Approved' ? 'green' : c.status === 'Rejected' ? 'red' : c.status === 'Pending' ? 'amber' : 'slate'}>
                  {c.status}
                </Badge>
                {c.status === 'Pending' && (
                  <button className={secondaryButton + ' px-2 py-1 text-xs'} onClick={() => cancel(c)}>
                    <X className="size-3.5" /> Cancel
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}
      </section>

      {selected && (
        <Modal
          title={formatDate(selected.date)}
          onClose={() => setSelected(null)}
          footer={
            canCorrect(selected) ? (
              <button className={primaryButton} onClick={() => (setCorrecting(selected), setSelected(null))}>
                <PencilLine className="size-4" /> Request correction
              </button>
            ) : undefined
          }
        >
          <dl className="grid grid-cols-2 gap-4 text-sm">
            <div>
              <dt className="text-muted text-xs uppercase">Status</dt>
              <dd className="mt-0.5 font-medium">
                {STATUS[selected.status].label || '—'} {selected.late && <Badge tone="amber">Late</Badge>}
              </dd>
            </div>
            <div>
              <dt className="text-muted text-xs uppercase">Worked</dt>
              <dd className="mt-0.5 font-medium">{selected.checkOut ? hours(selected.workedMinutes) : '—'}</dd>
            </div>
            <div>
              <dt className="text-muted text-xs uppercase">Check in</dt>
              <dd className="mt-0.5 font-medium">{hhmm(selected.checkIn)}</dd>
            </div>
            <div>
              <dt className="text-muted text-xs uppercase">Check out</dt>
              <dd className="mt-0.5 font-medium">{hhmm(selected.checkOut)}</dd>
            </div>
            {selected.holidayName && <div className="col-span-2">Holiday: {selected.holidayName}</div>}
            {selected.isCorrected && <div className="text-muted col-span-2 text-xs">These times were corrected.</div>}
            {pendingDates.has(selected.date) && <div className="col-span-2 text-xs text-amber-700">A correction for this day is waiting for approval.</div>}
          </dl>
        </Modal>
      )}

      {correcting && (
        <CorrectionForm
          day={correcting}
          onClose={() => setCorrecting(null)}
          onSent={() => {
            setCorrecting(null)
            reload()
          }}
        />
      )}
    </div>
  )
}
