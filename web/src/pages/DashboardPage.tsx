import { useEffect, useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { ArrowRight, CalendarDays, CheckSquare, DatabaseBackup, Plane, UserCheck, Users, Wallet } from 'lucide-react'
import { dashboardApi, type Dashboard } from '../lib/api'
import { useAuth } from '../auth/AuthContext'
import { visibleNav } from '../layout/nav'
import { ErrorBanner } from '../components/ui'
import { MONTHS } from '../lib/attendance'
import { formatDate, formatDateTime, rupees } from '../lib/format'
import { TodayCard } from './attendance/TodayCard'

function Card(props: { icon: typeof Users; title: string; to?: string; tone?: 'warn' | 'ok'; children: ReactNode }) {
  const body = (
    <>
      <div className="flex items-center justify-between gap-2">
        <div className="text-muted flex items-center gap-2 text-sm font-medium">
          <props.icon className="size-4" />
          {props.title}
        </div>
        {props.to && <ArrowRight className="text-muted size-4" />}
      </div>
      <div className="mt-2">{props.children}</div>
    </>
  )
  const cls =
    'block rounded-xl border bg-white p-5 transition ' +
    (props.tone === 'warn' ? 'border-amber-300 bg-amber-50/40' : 'border-line') +
    (props.to ? ' hover:border-brand-500 hover:shadow-sm' : '')
  return props.to ? (
    <Link to={props.to} className={cls}>
      {body}
    </Link>
  ) : (
    <section className={cls}>{body}</section>
  )
}

const Big = ({ children }: { children: ReactNode }) => <div className="text-3xl font-bold">{children}</div>
const Small = ({ children }: { children: ReactNode }) => <div className="text-muted mt-1 text-xs">{children}</div>

export function DashboardPage() {
  const { user } = useAuth()
  const firstName = user?.name.split(' ')[0] ?? ''
  const [d, setD] = useState<Dashboard | null>(null)
  const [error, setError] = useState<string | null>(null)
  const shortcuts = visibleNav(user?.permissions).filter((n) => n.path !== '/')

  useEffect(() => {
    let live = true
    dashboardApi
      .get()
      .then((x) => live && setD(x))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the dashboard.'))
    return () => {
      live = false
    }
  }, [])

  return (
    <div className="mx-auto max-w-7xl space-y-6 p-4 lg:p-8">
      <section className="bg-brand-gradient rounded-2xl p-6 text-white lg:p-8">
        <p className="text-xs font-semibold tracking-[0.25em] text-white/85">AAKAM HRMS</p>
        <h2 className="mt-2 text-2xl font-bold lg:text-3xl">Welcome, {firstName}</h2>
        <p className="mt-2 text-white/90">{user?.tenantName}</p>
      </section>

      <TodayCard compact />
      <ErrorBanner message={error} />

      {d && (
        <>
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            {d.approvalsWaiting > 0 && (
              <Card icon={CheckSquare} title="Waiting for you" to="/approvals" tone="warn">
                <Big>{d.approvalsWaiting}</Big>
                <Small>leave requests and corrections to decide</Small>
              </Card>
            )}
            {d.employeeLinked && (
              <Card icon={CalendarDays} title="My requests" to="/leave">
                <Big>{d.myPendingLeave + d.myPendingCorrections}</Big>
                <Small>
                  waiting · {d.myPendingLeave} leave, {d.myPendingCorrections} correction{d.myPendingCorrections === 1 ? '' : 's'}
                </Small>
              </Card>
            )}
            <Card icon={Plane} title="On leave today" to="/leave/calendar">
              {d.onLeaveToday.length === 0 ? (
                <div className="text-sm">Nobody</div>
              ) : (
                <ul className="space-y-0.5 text-sm">
                  {d.onLeaveToday.slice(0, 5).map((p) => (
                    <li key={p.name}>
                      {p.name}
                      {p.halfDay && <span className="text-muted"> (half day)</span>}
                    </li>
                  ))}
                  {d.onLeaveToday.length > 5 && <li className="text-muted">and {d.onLeaveToday.length - 5} more</li>}
                </ul>
              )}
            </Card>
            <Card icon={CalendarDays} title="Next holidays" to="/organization/holidays">
              {d.upcomingHolidays.length === 0 ? (
                <div className="text-sm">None entered</div>
              ) : (
                <ul className="space-y-0.5 text-sm">
                  {d.upcomingHolidays.map((h) => (
                    <li key={h.id}>
                      <span className="font-medium">{formatDate(h.date)}</span> · {h.name}
                    </li>
                  ))}
                </ul>
              )}
            </Card>
          </div>

          {(d.headcount || d.attendanceToday || d.payroll || d.backup) && (
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              {d.attendanceToday && (
                <Card icon={UserCheck} title="Attendance today" to="/attendance/team">
                  {d.attendanceToday.workingDay ? (
                    <>
                      <Big>
                        {d.attendanceToday.checkedIn}
                        <span className="text-muted text-lg font-normal"> / {d.attendanceToday.expected}</span>
                      </Big>
                      <Small>
                        checked in · {d.attendanceToday.notCheckedIn} not yet · {d.attendanceToday.late} late · {d.attendanceToday.onLeave} on leave
                      </Small>
                    </>
                  ) : (
                    <div className="text-sm">{d.attendanceToday.holidayName ?? 'Weekly off'} — no attendance expected</div>
                  )}
                </Card>
              )}
              {d.headcount && (
                <Card icon={Users} title="Headcount" to="/employees">
                  <Big>{d.headcount.active + d.headcount.onNotice}</Big>
                  <Small>
                    {d.headcount.onNotice > 0 && `${d.headcount.onNotice} on notice · `}
                    {d.headcount.joinedThisMonth} joined, {d.headcount.leftThisMonth} left this month
                  </Small>
                  <ul className="mt-2 space-y-0.5 text-xs">
                    {d.headcount.byDepartment.slice(0, 4).map((x) => (
                      <li key={x.department} className="flex justify-between">
                        <span>{x.department}</span>
                        <span className="font-medium">{x.count}</span>
                      </li>
                    ))}
                  </ul>
                </Card>
              )}
              {d.payroll && (
                <Card icon={Wallet} title="Payroll" to="/payroll/runs" tone={d.payroll.missingSalaries > 0 ? 'warn' : undefined}>
                  {d.payroll.year ? (
                    <>
                      <Big>{rupees(d.payroll.netPay)}</Big>
                      <Small>
                        net pay, {MONTHS[d.payroll.month - 1]} {d.payroll.year} ({d.payroll.status.toLowerCase()}) · {d.payroll.employees} payslips
                      </Small>
                    </>
                  ) : (
                    <div className="text-sm">No payroll run yet</div>
                  )}
                  {d.payroll.missingSalaries > 0 && <div className="mt-1 text-xs text-amber-800">{d.payroll.missingSalaries} without a salary</div>}
                </Card>
              )}
              {d.backup && (
                <Card icon={DatabaseBackup} title="Backup" tone={d.backup.configured && !d.backup.ok ? 'warn' : undefined}>
                  {!d.backup.configured ? (
                    <div className="text-muted text-sm">{d.backup.message}</div>
                  ) : (
                    <>
                      <div className={'text-lg font-bold ' + (d.backup.ok ? 'text-emerald-700' : 'text-amber-800')}>
                        {d.backup.ok ? 'OK' : 'Needs attention'}
                      </div>
                      <Small>
                        Last: {formatDateTime(d.backup.lastRunUtc)}
                        {d.backup.sizeMb != null && ` · ${d.backup.sizeMb} MB`}
                      </Small>
                      {!d.backup.ok && d.backup.message && <div className="mt-1 text-xs text-amber-800">{d.backup.message}</div>}
                    </>
                  )}
                </Card>
              )}
            </div>
          )}
        </>
      )}

      <div>
        <h3 className="mb-3 text-lg font-semibold">Go to</h3>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 xl:grid-cols-5">
          {shortcuts.map((m) => (
            <Link key={m.path} to={m.path} className="border-line hover:border-brand-500 flex items-center gap-3 rounded-xl border bg-white p-3 transition">
              <div className="bg-brand-50 text-brand-600 grid size-9 shrink-0 place-items-center rounded-lg">
                <m.icon className="size-4" />
              </div>
              <span className="text-sm font-medium">{m.label}</span>
            </Link>
          ))}
        </div>
      </div>
    </div>
  )
}
