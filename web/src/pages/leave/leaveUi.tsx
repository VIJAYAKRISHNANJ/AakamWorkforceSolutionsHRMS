import type { LeaveStatus } from '../../lib/api'
import { Badge } from '../../components/ui'

export function LeaveStatusBadge({ status }: { status: LeaveStatus }) {
  const tone = status === 'Approved' ? 'green' : status === 'Rejected' ? 'red' : status === 'Pending' ? 'amber' : 'slate'
  return <Badge tone={tone}>{status === 'Pending' ? 'Waiting' : status}</Badge>
}
