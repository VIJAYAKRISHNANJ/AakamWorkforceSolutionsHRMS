import { Link } from 'react-router-dom'
import { ArrowRight } from 'lucide-react'
import { useAuth } from '../auth/AuthContext'
import { visibleNav } from '../layout/nav'
import { TodayCard } from './attendance/TodayCard'

export function DashboardPage() {
  const { user } = useAuth()
  const firstName = user?.name.split(' ')[0] ?? ''
  const modules = visibleNav(user?.permissions).filter((n) => n.path !== '/')

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <section className="bg-brand-gradient rounded-2xl p-6 text-white lg:p-8">
        <p className="text-xs font-semibold tracking-[0.25em] text-white/85">AAKAM HRMS</p>
        <h2 className="mt-2 text-2xl font-bold lg:text-3xl">Welcome, {firstName}</h2>
        <p className="mt-2 max-w-2xl text-white/90">
          You are signed in to {user?.tenantName}. Each module below unlocks in the build phase shown on its card.
        </p>
      </section>

      <div className="mt-6">
        <TodayCard compact />
      </div>

      <h3 className="mt-8 mb-4 text-lg font-semibold">Modules</h3>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {modules.map((m) => (
          <Link
            key={m.path}
            to={m.path}
            className="group border-line hover:border-brand-500 rounded-xl border bg-white p-5 transition hover:shadow-md"
          >
            <div className="flex items-start justify-between">
              <div className="bg-brand-50 text-brand-600 grid size-10 place-items-center rounded-lg">
                <m.icon className="size-5" />
              </div>
              <span className="text-muted rounded-full bg-slate-100 px-2.5 py-1 text-xs font-medium">
                Phase {m.phase}
              </span>
            </div>
            <h4 className="mt-4 font-semibold">{m.label}</h4>
            <p className="text-muted mt-1 text-sm">{m.description}</p>
            <span className="text-brand-600 mt-3 inline-flex items-center gap-1 text-sm font-medium opacity-0 transition group-hover:opacity-100">
              Open <ArrowRight className="size-4" />
            </span>
          </Link>
        ))}
      </div>
    </div>
  )
}
