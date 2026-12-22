import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { CalendarCheck, Settings2, Table2, Users } from 'lucide-react'
import { useAuth } from '../../auth/AuthContext'
import { MyAttendanceTab } from './MyAttendanceTab'
import { RegisterTab } from './RegisterTab'
import { RulesTab, TeamTab } from './TeamAndRules'

// Everyone has My attendance and Team (their direct reports); HR gets the register and the rules
const TABS = [
  { path: 'me', label: 'My attendance', icon: CalendarCheck, perm: null, element: <MyAttendanceTab /> },
  { path: 'team', label: 'Team today', icon: Users, perm: null, element: <TeamTab /> },
  { path: 'register', label: 'Register', icon: Table2, perm: 'attendance.read', element: <RegisterTab /> },
  { path: 'rules', label: 'Shift rules', icon: Settings2, perm: 'attendance.manage', element: <RulesTab /> },
]

export function AttendancePage() {
  const { user } = useAuth()
  const tabs = TABS.filter((t) => !t.perm || user?.permissions.includes(t.perm))

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Workforce</p>
        <h2 className="mt-1 text-2xl font-bold">Attendance</h2>
      </div>

      <nav className="border-line mb-6 flex gap-1 overflow-x-auto border-b" aria-label="Attendance sections">
        {tabs.map((t) => (
          <NavLink
            key={t.path}
            to={`/attendance/${t.path}`}
            className={({ isActive }) =>
              'flex shrink-0 items-center gap-2 border-b-2 px-3 py-2.5 text-sm font-medium transition ' +
              (isActive ? 'border-brand-500 text-brand-600' : 'text-muted hover:text-ink border-transparent')
            }
          >
            <t.icon className="size-4" />
            {t.label}
          </NavLink>
        ))}
      </nav>

      <Routes>
        {tabs.map((t) => (
          <Route key={t.path} path={t.path} element={t.element} />
        ))}
        <Route path="*" element={<Navigate to="me" replace />} />
      </Routes>
    </div>
  )
}
