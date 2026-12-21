import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { History, KeyRound, ScrollText, Users } from 'lucide-react'
import { useAuth } from '../../auth/AuthContext'
import { AuditTab, LoginHistoryTab } from './AuditTab'
import { RolesTab } from './RolesTab'
import { UsersTab } from './UsersTab'

const TABS = [
  { path: 'users', label: 'Users', icon: Users, perm: 'users.read', element: <UsersTab /> },
  { path: 'roles', label: 'Roles', icon: KeyRound, perm: 'roles.read', element: <RolesTab /> },
  { path: 'audit', label: 'Audit log', icon: ScrollText, perm: 'audit.read', element: <AuditTab /> },
  { path: 'sign-ins', label: 'Sign-in history', icon: History, perm: 'audit.read', element: <LoginHistoryTab /> },
]

export function AdminPage() {
  const { user } = useAuth()
  const tabs = TABS.filter((t) => user?.permissions.includes(t.perm))

  if (tabs.length === 0)
    return (
      <div className="mx-auto max-w-3xl p-4 lg:p-8">
        <div className="border-line rounded-2xl border bg-white p-8 text-center">
          <h2 className="text-xl font-bold">No access</h2>
          <p className="text-muted mt-2">Your role does not include user or audit administration.</p>
        </div>
      </div>
    )

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <div className="mb-6">
        <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Administration</p>
        <h2 className="mt-1 text-2xl font-bold">Users &amp; Roles</h2>
      </div>

      <nav className="border-line mb-6 flex gap-1 overflow-x-auto border-b" aria-label="Administration sections">
        {tabs.map((t) => (
          <NavLink
            key={t.path}
            to={`/admin/${t.path}`}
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
