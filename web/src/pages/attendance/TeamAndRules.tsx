import { useEffect, useState, type FormEvent } from 'react'
import { Check, Loader2 } from 'lucide-react'
import { attendanceApi, type AttendanceSettings, type TeamMemberToday } from '../../lib/api'
import { Badge, EmptyState, ErrorBanner } from '../../components/ui'
import { inputClass, primaryButton } from '../../components/styles'
import { hhmm, STATUS } from '../../lib/attendance'

/** Today's status of the people who report to me (everyone, for HR). */
export function TeamTab() {
  const [team, setTeam] = useState<TeamMemberToday[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    attendanceApi
      .team()
      .then((t) => live && setTeam(t))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the team.'))
    return () => {
      live = false
    }
  }, [])

  if (error) return <ErrorBanner message={error} />
  if (!team)
    return (
      <div className="text-muted flex items-center gap-2 text-sm">
        <Loader2 className="size-4 animate-spin" /> Loading…
      </div>
    )
  if (team.length === 0) return <EmptyState>Nobody reports to you yet. HR sets “Reports to” on each employee.</EmptyState>

  const inNow = team.filter((t) => t.day.checkIn && !t.day.checkOut).length
  return (
    <div>
      <p className="text-muted mb-3 text-sm">
        {inNow} of {team.length} checked in now · {team.filter((t) => t.day.late).length} late
      </p>
      <ul className="border-line divide-line divide-y rounded-xl border bg-white">
        {team.map((t) => (
          <li key={t.employeeId} className="flex flex-wrap items-center gap-3 px-4 py-3 text-sm">
            <div className="min-w-0 flex-1">
              <div className="font-medium">{t.name}</div>
              <div className="text-muted text-xs">
                {t.employeeCode}
                {t.department && ` · ${t.department}`}
              </div>
            </div>
            <div className="text-muted text-xs">
              in {hhmm(t.day.checkIn)} · out {hhmm(t.day.checkOut)}
            </div>
            {t.day.late && <Badge tone="amber">Late</Badge>}
            <Badge tone={STATUS[t.day.status].badge}>{STATUS[t.day.status].label || 'Not checked in'}</Badge>
          </li>
        ))}
      </ul>
    </div>
  )
}

const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']

/** The office shift: start and end, grace time, full and half day, weekly offs. */
export function RulesTab() {
  const [form, setForm] = useState<AttendanceSettings | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    attendanceApi
      .settings()
      .then(setForm)
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load the rules.'))
  }, [])

  if (!form)
    return error ? (
      <ErrorBanner message={error} />
    ) : (
      <div className="text-muted flex items-center gap-2 text-sm">
        <Loader2 className="size-4 animate-spin" /> Loading…
      </div>
    )

  const toggleDay = (d: string) =>
    setForm({ ...form, weeklyOffDays: form.weeklyOffDays.includes(d) ? form.weeklyOffDays.filter((x) => x !== d) : [...form.weeklyOffDays, d] })
  const toggleSat = (w: number) =>
    setForm({ ...form, offSaturdays: form.offSaturdays.includes(w) ? form.offSaturdays.filter((x) => x !== w) : [...form.offSaturdays, w] })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    setSaved(false)
    try {
      setForm(await attendanceApi.saveSettings(form!))
      setSaved(true)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  const num = (key: 'graceMinutes' | 'fullDayMinutes' | 'halfDayMinutes', label: string, hint: string) => (
    <div>
      <label className="mb-1.5 block text-sm font-medium" htmlFor={`r-${key}`}>
        {label}
      </label>
      <input
        id={`r-${key}`}
        type="number"
        min={0}
        className={inputClass}
        value={form[key]}
        onChange={(e) => setForm({ ...form, [key]: Number(e.target.value) })}
      />
      <p className="text-muted mt-1 text-xs">{hint}</p>
    </div>
  )

  return (
    <form onSubmit={submit} className="max-w-3xl space-y-5">
      <ErrorBanner message={error} />
      <section className="border-line grid gap-4 rounded-xl border bg-white p-5 sm:grid-cols-2">
        <h3 className="font-semibold sm:col-span-2">Office shift</h3>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="r-start">
            Starts at
          </label>
          <input id="r-start" type="time" className={inputClass} value={form.shiftStart} onChange={(e) => setForm({ ...form, shiftStart: e.target.value })} required />
        </div>
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="r-end">
            Ends at
          </label>
          <input id="r-end" type="time" className={inputClass} value={form.shiftEnd} onChange={(e) => setForm({ ...form, shiftEnd: e.target.value })} required />
        </div>
        {num('graceMinutes', 'Grace time (minutes)', `Checking in after ${form.shiftStart} + this counts as late.`)}
        {num('fullDayMinutes', 'Full day (minutes worked)', `${(form.fullDayMinutes / 60).toFixed(1)} hours or more is Present.`)}
        {num('halfDayMinutes', 'Half day (minutes worked)', `${(form.halfDayMinutes / 60).toFixed(1)} hours or more is a half day; less is Absent.`)}
      </section>

      <section className="border-line rounded-xl border bg-white p-5">
        <h3 className="mb-3 font-semibold">Weekly off</h3>
        <div className="flex flex-wrap gap-2">
          {DAYS.map((d) => (
            <label
              key={d}
              className={
                'cursor-pointer rounded-lg border px-3 py-1.5 text-sm ' +
                (form.weeklyOffDays.includes(d) ? 'border-brand-500 bg-brand-50 text-brand-700' : 'border-line')
              }
            >
              <input type="checkbox" className="sr-only" checked={form.weeklyOffDays.includes(d)} onChange={() => toggleDay(d)} />
              {d.slice(0, 3)}
            </label>
          ))}
        </div>
        {!form.weeklyOffDays.includes('Saturday') && (
          <div className="mt-4">
            <p className="mb-2 text-sm font-medium">Saturdays off in some weeks</p>
            <div className="flex flex-wrap gap-2">
              {[1, 2, 3, 4, 5].map((w) => (
                <label
                  key={w}
                  className={
                    'cursor-pointer rounded-lg border px-3 py-1.5 text-sm ' +
                    (form.offSaturdays.includes(w) ? 'border-brand-500 bg-brand-50 text-brand-700' : 'border-line')
                  }
                >
                  <input type="checkbox" className="sr-only" checked={form.offSaturdays.includes(w)} onChange={() => toggleSat(w)} />
                  {['1st', '2nd', '3rd', '4th', '5th'][w - 1]}
                </label>
              ))}
            </div>
            <p className="text-muted mt-1 text-xs">For example 2nd and 4th Saturday off. Holidays come from Organization → Holidays.</p>
          </div>
        )}
      </section>

      <div className="flex items-center justify-end gap-3">
        {saved && (
          <span className="flex items-center gap-1 text-sm text-emerald-700">
            <Check className="size-4" /> Saved
          </span>
        )}
        <button className={primaryButton} disabled={busy}>
          {busy && <Loader2 className="size-4 animate-spin" />}
          Save rules
        </button>
      </div>
    </form>
  )
}
