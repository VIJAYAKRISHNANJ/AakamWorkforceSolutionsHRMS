import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { BadgeCheck, Building2, CalendarDays, Network } from 'lucide-react'
import { useAuth } from '../../auth/AuthContext'
import { CompanyTab } from './CompanyTab'
import { DepartmentsTab, DesignationsTab } from './MasterListTabs'
import { HolidaysTab } from './HolidaysTab'

// Holidays, departments and designations are visible to everyone; company details need company.read
const TABS = [
  { path: 'holidays', label: 'Holidays', icon: CalendarDays, perm: null, element: <HolidaysTab /> },
  { path: 'departments', label: 'Departments', icon: Network, perm: null, element: <DepartmentsTab /> },
  { path: 'designations', label: 'Designations', icon: BadgeCheck, perm: null, element: <DesignationsTab /> },
  { path: 'company', label: 'Company details', icon: Building2, perm: 'company.read', element: <CompanyTab /> },
]

export function OrganizationPage() {
  const { user } = useAuth()
  const tabs = TABS.filter((t) => !t.perm || user?.permissions.includes(t.perm))

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Company setup</p>
        <h2 className="mt-1 text-2xl font-bold">Organization</h2>
      </div>

      <nav className="border-line mb-6 flex gap-1 overflow-x-auto border-b" aria-label="Organization sections">
        {tabs.map((t) => (
          <NavLink
            key={t.path}
            to={`/organization/${t.path}`}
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
        <Route path="*" element={<Navigate to={tabs[0].path} replace />} />
      </Routes>
    </div>
  )
}
