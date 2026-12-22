import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { Clock, Loader2, LogIn, LogOut, MapPin } from 'lucide-react'
import { ApiError, attendanceApi, type AttendanceToday } from '../../lib/api'
import { Badge, ErrorBanner } from '../../components/ui'
import { primaryButton, secondaryButton } from '../../components/styles'
import { currentLocation, hhmm, hours, locationPreference, STATUS } from '../../lib/attendance'

function useClock() {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 15_000)
    return () => clearInterval(t)
  }, [])
  return now
}

/**
 * Today's attendance with the Check in / Check out button.
 * On the dashboard (compact) it hides itself for people without an employee record.
 */
export function TodayCard({ compact = false, onChanged }: { compact?: boolean; onChanged?: () => void }) {
  const now = useClock()
  const [today, setToday] = useState<AttendanceToday | null>(null)
  const [notLinked, setNotLinked] = useState(false)
  const [shareLocation, setShareLocation] = useState(locationPreference.get)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    attendanceApi
      .today()
      .then((t) => live && setToday(t))
      .catch((err) => {
        if (!live) return
        if (err instanceof ApiError && err.status === 404) setNotLinked(true)
        else setError(err instanceof Error ? err.message : 'Could not load today’s attendance.')
      })
    return () => {
      live = false
    }
  }, [])

  async function punch(kind: 'in' | 'out') {
    setBusy(true)
    setError(null)
    try {
      const loc = shareLocation ? await currentLocation() : null
      setToday(kind === 'in' ? await attendanceApi.checkIn(loc) : await attendanceApi.checkOut(loc))
      onChanged?.()
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  if (notLinked)
    return compact ? null : (
      <section className="border-line rounded-xl border bg-white p-5 text-sm">
        Your sign-in is not linked to an employee record yet, so attendance is not available. Ask HR to link it under Employees.
      </section>
    )

  if (!today)
    return (
      <section className="border-line rounded-xl border bg-white p-5">
        <ErrorBanner message={error} />
        {!error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading today…
          </div>
        )}
      </section>
    )

  const d = today.day
  const checkedIn = !!d.checkIn
  const checkedOut = !!d.checkOut
  const status = STATUS[d.status]
  const runningMinutes = checkedIn && !checkedOut ? workedSoFar(today, now) : d.workedMinutes

  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <ErrorBanner message={error} />
      <div className="flex flex-col gap-5 sm:flex-row sm:items-center">
        <div className="flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <h3 className="font-semibold">Today</h3>
            {status.label && <Badge tone={status.badge}>{status.label}</Badge>}
            {d.late && <Badge tone="amber">Late</Badge>}
            {d.holidayName && <Badge>{d.holidayName}</Badge>}
          </div>
          <p className="text-muted mt-1 text-sm">
            {now.toLocaleDateString('en-IN', { weekday: 'long', day: 'numeric', month: 'long' })} · Shift {today.settings.shiftStart}–
            {today.settings.shiftEnd}
          </p>
          <div className="mt-3 grid grid-cols-3 gap-3 text-sm">
            <div>
              <div className="text-muted text-xs uppercase">In</div>
              <div className="text-lg font-semibold">{hhmm(d.checkIn)}</div>
            </div>
            <div>
              <div className="text-muted text-xs uppercase">Out</div>
              <div className="text-lg font-semibold">{hhmm(d.checkOut)}</div>
            </div>
            <div>
              <div className="text-muted text-xs uppercase">Worked</div>
              <div className="text-lg font-semibold">{checkedIn ? hours(runningMinutes) : '—'}</div>
            </div>
          </div>
        </div>

        <div className="flex flex-col gap-2 sm:w-56">
          {!checkedIn ? (
            <button className={primaryButton + ' py-3 text-base'} onClick={() => punch('in')} disabled={busy}>
              {busy ? <Loader2 className="size-5 animate-spin" /> : <LogIn className="size-5" />}
              Check in
            </button>
          ) : (
            <button className={(checkedOut ? secondaryButton : primaryButton) + ' py-3 text-base'} onClick={() => punch('out')} disabled={busy}>
              {busy ? <Loader2 className="size-5 animate-spin" /> : <LogOut className="size-5" />}
              {checkedOut ? 'Check out again' : 'Check out'}
            </button>
          )}
          <label className="text-muted flex items-center gap-2 text-xs">
            <input
              type="checkbox"
              className="accent-brand-500"
              checked={shareLocation}
              onChange={(e) => {
                setShareLocation(e.target.checked)
                locationPreference.set(e.target.checked)
              }}
            />
            <MapPin className="size-3.5" /> Share my location when I punch
          </label>
          {compact && (
            <Link to="/attendance" className="text-brand-600 inline-flex items-center gap-1 text-xs font-medium hover:underline">
              <Clock className="size-3.5" /> My attendance this month
            </Link>
          )}
        </div>
      </div>
    </section>
  )
}

/** Minutes since today's check-in, for the running counter (the office and the device share a time zone). */
function workedSoFar(t: AttendanceToday, now: Date) {
  if (!t.day.checkIn) return 0
  const [h, m] = t.day.checkIn.split(':').map(Number)
  const start = new Date(now)
  start.setHours(h, m, 0, 0)
  return Math.max(0, Math.floor((now.getTime() - start.getTime()) / 60000))
}
