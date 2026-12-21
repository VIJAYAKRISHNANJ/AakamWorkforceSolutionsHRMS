import { useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Bell, KeyRound, LogOut, Menu, Search, X } from 'lucide-react'
import { Brand } from '../components/Brand'
import { useAuth } from '../auth/AuthContext'
import { MOBILE_TABS, NAV, visibleNav, type NavItem } from './nav'

const SECTIONS = ['Overview', 'Organization', 'Recruitment', 'Workforce', 'Payroll', 'Growth', 'System'] as const

function SideNav({ onNavigate }: { onNavigate?: () => void }) {
  const { user } = useAuth()
  const items = visibleNav(user?.permissions)
  return (
    <nav className="flex-1 space-y-6 overflow-y-auto px-3 py-4">
      {SECTIONS.filter((section) => items.some((n) => n.section === section)).map((section) => (
        <div key={section}>
          <p className="text-muted px-3 pb-2 text-[11px] font-semibold tracking-[0.18em] uppercase">{section}</p>
          <ul className="space-y-0.5">
            {items.filter((n) => n.section === section).map((item) => (
              <li key={item.path}>
                <NavLink
                  to={item.path}
                  end={item.path === '/'}
                  onClick={onNavigate}
                  className={({ isActive }) =>
                    'flex items-center gap-3 rounded-lg px-3 py-2 text-sm transition ' +
                    (isActive
                      ? 'bg-brand-50 text-brand-600 font-semibold'
                      : 'text-slate-600 hover:bg-slate-100 hover:text-ink')
                  }
                >
                  <item.icon className="size-[18px] shrink-0" />
                  {item.label}
                </NavLink>
              </li>
            ))}
          </ul>
        </div>
      ))}
    </nav>
  )
}

export function AppShell() {
  const { user, logout } = useAuth()
  const [drawerOpen, setDrawerOpen] = useState(false)
  const location = useLocation()
  const current = NAV.find((n) => (n.path === '/' ? location.pathname === '/' : location.pathname.startsWith(n.path)))
  const initials = (user?.name ?? '?')
    .split(' ')
    .map((p) => p[0])
    .slice(0, 2)
    .join('')
    .toUpperCase()

  const tabs = MOBILE_TABS.map((p) => NAV.find((n) => n.path === p)).filter(Boolean) as NavItem[]

  return (
    <div className="flex h-full">
      {/* Sidebar — laptop and desktop */}
      <aside className="border-line hidden w-64 shrink-0 flex-col border-r bg-white lg:flex">
        <div className="border-line border-b px-5 py-4">
          <Brand />
        </div>
        <SideNav />
      </aside>

      {/* Drawer — phones and tablets */}
      {drawerOpen && (
        <div className="fixed inset-0 z-40 lg:hidden">
          <div className="absolute inset-0 bg-slate-900/40" onClick={() => setDrawerOpen(false)} />
          <aside className="relative flex h-full w-72 flex-col bg-white shadow-xl">
            <div className="border-line flex items-center justify-between border-b px-5 py-4">
              <Brand compact />
              <button aria-label="Close menu" onClick={() => setDrawerOpen(false)} className="rounded p-1">
                <X className="size-5" />
              </button>
            </div>
            <SideNav onNavigate={() => setDrawerOpen(false)} />
          </aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        {/* Top bar */}
        <header className="border-line flex h-16 shrink-0 items-center gap-3 border-b bg-white px-4 lg:px-6">
          <button aria-label="Open menu" onClick={() => setDrawerOpen(true)} className="rounded p-1 lg:hidden">
            <Menu className="size-6" />
          </button>
          <h1 className="truncate text-lg font-semibold lg:hidden">{current?.label ?? 'Aakam HRMS'}</h1>

          <div className="relative hidden max-w-md flex-1 md:block">
            <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
            <input
              placeholder="Search employees, candidates, clients…"
              className="border-line bg-surface focus:border-brand-500 focus:ring-brand-100 w-full rounded-lg border py-2 pr-3 pl-9 text-sm outline-none focus:ring-4"
            />
          </div>

          <div className="ml-auto flex items-center gap-2">
            <NavLink to="/notifications" aria-label="Notifications" className="text-muted hover:text-ink rounded-lg p-2">
              <Bell className="size-5" />
            </NavLink>
            <div className="hidden text-right leading-tight sm:block">
              <div className="text-sm font-semibold">{user?.name}</div>
              <div className="text-muted text-xs">{user?.tenantName}</div>
            </div>
            <div className="bg-brand-gradient grid size-9 place-items-center rounded-full text-sm font-semibold text-white">
              {initials}
            </div>
            <NavLink
              to="/change-password"
              aria-label="Change password"
              title="Change password"
              className="text-muted hover:text-ink rounded-lg p-2"
            >
              <KeyRound className="size-5" />
            </NavLink>
            <button
              onClick={logout}
              aria-label="Sign out"
              title="Sign out"
              className="text-muted rounded-lg p-2 hover:bg-red-50 hover:text-red-600"
            >
              <LogOut className="size-5" />
            </button>
          </div>
        </header>

        <main className="flex-1 overflow-y-auto pb-20 lg:pb-0">
          <Outlet />
        </main>

        {/* Bottom tabs — phones only */}
        <nav className="border-line fixed inset-x-0 bottom-0 z-30 flex border-t bg-white pb-[env(safe-area-inset-bottom)] lg:hidden">
          {tabs.map((t) => (
            <NavLink
              key={t.path}
              to={t.path}
              end={t.path === '/'}
              className={({ isActive }) =>
                'flex min-h-14 flex-1 flex-col items-center justify-center gap-0.5 text-[11px] ' +
                (isActive ? 'text-brand-600 font-semibold' : 'text-muted')
              }
            >
              <t.icon className="size-5" />
              {t.label === 'My Approvals' ? 'Approvals' : t.label}
            </NavLink>
          ))}
          <button
            onClick={() => setDrawerOpen(true)}
            className="text-muted flex min-h-14 flex-1 flex-col items-center justify-center gap-0.5 text-[11px]"
          >
            <Menu className="size-5" />
            More
          </button>
        </nav>
      </div>
    </div>
  )
}
