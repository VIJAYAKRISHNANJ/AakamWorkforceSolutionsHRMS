import { useEffect, useState } from 'react'
import { ChevronLeft, ChevronRight, Loader2 } from 'lucide-react'
import { leaveApi, type LeaveCalendarEntry } from '../../lib/api'
import { Badge, EmptyState, ErrorBanner } from '../../components/ui'
import { secondaryButton } from '../../components/styles'
import { MONTHS, shiftMonth } from '../../lib/attendance'
import { leaveSpan } from '../../lib/leave'
import { initials } from '../../lib/employeeOptions'

/** Who is on leave this month: approved leave, and requests still waiting. */
export function TeamCalendarTab() {
  const [ym, setYm] = useState(() => ({ year: new Date().getFullYear(), month: new Date().getMonth() + 1 }))
  const [entries, setEntries] = useState<LeaveCalendarEntry[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    leaveApi
      .calendar(ym.year, ym.month)
      .then((e) => live && (setEntries(e), setError(null)))
      .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load the calendar.'))
    return () => {
      live = false
    }
  }, [ym])

  return (
    <div>
      <div className="mb-4 flex items-center gap-2">
        <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, -1))} aria-label="Previous month">
          <ChevronLeft className="size-4" />
        </button>
        <span className="w-40 text-center text-lg font-semibold">
          {MONTHS[ym.month - 1]} {ym.year}
        </span>
        <button className={secondaryButton + ' p-2'} onClick={() => setYm(shiftMonth(ym.year, ym.month, 1))} aria-label="Next month">
          <ChevronRight className="size-4" />
        </button>
      </div>
      <ErrorBanner message={error} />
      {!entries ? (
        !error && (
          <div className="text-muted flex items-center gap-2 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading…
          </div>
        )
      ) : entries.length === 0 ? (
        <EmptyState>Nobody is on leave this month.</EmptyState>
      ) : (
        <ul className="border-line divide-line divide-y rounded-xl border bg-white">
          {entries.map((e, i) => (
            <li key={`${e.employeeId}-${e.fromDate}-${i}`} className="flex flex-wrap items-center gap-3 px-4 py-3 text-sm">
              <div className="bg-brand-gradient flex size-9 shrink-0 items-center justify-center rounded-lg text-xs font-semibold text-white">
                {initials(e.name)}
              </div>
              <div className="min-w-0 flex-1">
                <div className="font-medium">{e.name}</div>
                <div className="text-muted text-xs">{e.department ?? ''}</div>
              </div>
              <div className="text-sm">{leaveSpan(e)}</div>
              {e.typeCode && <Badge tone="brand">{e.typeCode}</Badge>}
              {e.status === 'Pending' && <Badge tone="amber">Waiting</Badge>}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
