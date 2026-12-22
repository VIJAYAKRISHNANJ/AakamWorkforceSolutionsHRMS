// Shared leave helpers
import { formatDate } from './format'

/** "14 Mar 2026", "14 Mar 2026 (half day)" or "14 Mar 2026 – 18 Mar 2026" */
export function leaveSpan(r: { fromDate: string; toDate: string; halfDay: boolean }) {
  if (r.halfDay) return `${formatDate(r.fromDate)} (half day)`
  return r.fromDate === r.toDate ? formatDate(r.fromDate) : `${formatDate(r.fromDate)} – ${formatDate(r.toDate)}`
}
