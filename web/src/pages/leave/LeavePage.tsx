import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { CalendarDays, CalendarRange, ListChecks, Scale, Tags } from 'lucide-react'
import { useAuth } from '../../auth/AuthContext'
import { MyLeaveTab } from './MyLeaveTab'
import { TeamCalendarTab } from './TeamCalendarTab'
import { AllRequestsTab, BalancesTab, LeaveTypesTab } from './HrLeaveTabs'

// Everyone: My leave and the team calendar. HR: all requests, balances and leave types.
const TABS = [
  { path: 'me', label: 'My leave', icon: CalendarDays, perm: null, element: <MyLeaveTab /> },
  { path: 'calendar', label: 'Team calendar', icon: CalendarRange, perm: null, element: <TeamCalendarTab /> },
  { path: 'requests', label: 'All requests', icon: ListChecks, perm: 'leave.read', element: <AllRequestsTab /> },
  { path: 'balances', label: 'Balances', icon: Scale, perm: 'leave.read', element: <BalancesTab /> },
  { path: 'types', label: 'Leave types', icon: Tags, perm: 'leave.manage', element: <LeaveTypesTab /> },
]

export function LeavePage() {
  const { user } = useAuth()
  const tabs = TABS.filter((t) => !t.perm || user?.permissions.includes(t.perm))

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Workforce</p>
        <h2 className="mt-1 text-2xl font-bold">Leave</h2>
      </div>

      <nav className="border-line mb-6 flex gap-1 overflow-x-auto border-b" aria-label="Leave sections">
        {tabs.map((t) => (
          <NavLink
            key={t.path}
            to={`/leave/${t.path}`}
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
