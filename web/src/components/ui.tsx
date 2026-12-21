import { useEffect, type ReactNode } from 'react'
import { ChevronLeft, ChevronRight, X } from 'lucide-react'




export function Modal(props: { title: string; onClose: () => void; children: ReactNode; footer?: ReactNode; wide?: boolean }) {
  const { onClose } = props
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])

  return (
    <div className="fixed inset-0 z-50 flex items-end justify-center sm:items-center sm:p-4" role="dialog" aria-modal="true" aria-label={props.title}>
      <div className="absolute inset-0 bg-slate-900/40" onClick={onClose} />
      <div
        className={
          'relative flex max-h-[92vh] w-full flex-col rounded-t-2xl bg-white shadow-xl sm:rounded-2xl ' +
          (props.wide ? 'sm:max-w-2xl' : 'sm:max-w-lg')
        }
      >
        <div className="border-line flex items-center justify-between border-b px-5 py-4">
          <h3 className="text-lg font-semibold">{props.title}</h3>
          <button onClick={onClose} aria-label="Close" className="text-muted hover:text-ink rounded p-1">
            <X className="size-5" />
          </button>
        </div>
        <div className="overflow-y-auto px-5 py-4">{props.children}</div>
        {props.footer && <div className="border-line flex justify-end gap-2 border-t px-5 py-3">{props.footer}</div>}
      </div>
    </div>
  )
}

export function Pagination(props: { page: number; pageSize: number; total: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(props.total / props.pageSize))
  const first = props.total === 0 ? 0 : (props.page - 1) * props.pageSize + 1
  const last = Math.min(props.total, props.page * props.pageSize)
  return (
    <div className="text-muted flex items-center justify-between gap-3 pt-4 text-sm">
      <span>
        {first}–{last} of {props.total}
      </span>
      <div className="flex items-center gap-1">
        <button
          className="border-line rounded-lg border bg-white p-2 disabled:opacity-40"
          onClick={() => props.onPage(props.page - 1)}
          disabled={props.page <= 1}
          aria-label="Previous page"
        >
          <ChevronLeft className="size-4" />
        </button>
        <span className="px-2">
          Page {props.page} of {pages}
        </span>
        <button
          className="border-line rounded-lg border bg-white p-2 disabled:opacity-40"
          onClick={() => props.onPage(props.page + 1)}
          disabled={props.page >= pages}
          aria-label="Next page"
        >
          <ChevronRight className="size-4" />
        </button>
      </div>
    </div>
  )
}

const BADGE = {
  green: 'bg-emerald-50 text-emerald-700 ring-emerald-200',
  red: 'bg-red-50 text-red-700 ring-red-200',
  amber: 'bg-amber-50 text-amber-800 ring-amber-200',
  slate: 'bg-slate-100 text-slate-700 ring-slate-200',
  brand: 'bg-brand-50 text-brand-700 ring-brand-100',
}

export function Badge({ tone = 'slate', children }: { tone?: keyof typeof BADGE; children: ReactNode }) {
  return <span className={'inline-flex items-center rounded-full px-2 py-0.5 text-xs font-medium ring-1 ' + BADGE[tone]}>{children}</span>
}

export function ErrorBanner({ message }: { message: string | null }) {
  if (!message) return null
  return (
    <div role="alert" className="mb-4 rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm font-medium text-red-700">
      {message}
    </div>
  )
}

export function EmptyState({ children }: { children: ReactNode }) {
  return <div className="text-muted rounded-xl border border-dashed border-slate-300 bg-white p-8 text-center text-sm">{children}</div>
}
