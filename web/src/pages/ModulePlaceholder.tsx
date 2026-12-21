import { Link } from 'react-router-dom'
import { Hammer } from 'lucide-react'
import type { NavItem } from '../layout/nav'

export function ModulePlaceholder({ item }: { item: NavItem }) {
  return (
    <div className="mx-auto max-w-3xl p-4 lg:p-8">
      <div className="border-line rounded-2xl border bg-white p-8 text-center">
        <div className="bg-brand-50 text-brand-600 mx-auto grid size-14 place-items-center rounded-2xl">
          <item.icon className="size-7" />
        </div>
        <h2 className="mt-5 text-2xl font-bold">{item.label}</h2>
        <p className="text-muted mt-2">{item.description}</p>
        <div className="mt-6 inline-flex items-center gap-2 rounded-full bg-amber-50 px-4 py-2 text-sm font-medium text-amber-800">
          <Hammer className="size-4" /> Arrives in Phase {item.phase} of the build plan
        </div>
        <div className="mt-8">
          <Link to="/" className="text-brand-600 text-sm font-medium hover:underline">
            Back to dashboard
          </Link>
        </div>
      </div>
    </div>
  )
}
