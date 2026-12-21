import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Bell, CheckCheck, Loader2 } from 'lucide-react'
import { notificationsApi, type NotificationItem, type Paged } from '../lib/api'
import { EmptyState, ErrorBanner, Pagination } from '../components/ui'
import { secondaryButton } from '../components/styles'
import { formatDateTime } from '../lib/format'
import { announceNotificationsChanged } from '../lib/notificationEvents'

export function NotificationsPage() {
  const navigate = useNavigate()
  const [unreadOnly, setUnreadOnly] = useState(false)
  const [page, setPage] = useState(1)
  const [reloadKey, setReloadKey] = useState(0)
  const [result, setResult] = useState<{ key: string; data: Paged<NotificationItem> | null; error: string | null }>({
    key: '',
    data: null,
    error: null,
  })
  const want = `${unreadOnly}|${page}|${reloadKey}`

  useEffect(() => {
    let alive = true
    notificationsApi
      .list({ unreadOnly, page, pageSize: 20 })
      .then((data) => alive && setResult({ key: want, data, error: null }))
      .catch((e) => alive && setResult((r) => ({ ...r, key: want, error: e instanceof Error ? e.message : 'Could not load.' })))
    return () => {
      alive = false
    }
  }, [unreadOnly, page, want])

  async function open(n: NotificationItem) {
    if (!n.isRead) {
      await notificationsApi.markRead(n.id).catch(() => {})
      announceNotificationsChanged()
    }
    if (n.link) navigate(n.link)
    else setReloadKey((k) => k + 1)
  }

  async function markAll() {
    await notificationsApi.markAllRead().catch(() => {})
    announceNotificationsChanged()
    setReloadKey((k) => k + 1)
  }

  const { data, error } = result
  const loading = result.key !== want

  return (
    <div className="mx-auto max-w-3xl p-4 lg:p-8">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
        <div>
          <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Inbox</p>
          <h2 className="mt-1 text-2xl font-bold">Notifications</h2>
        </div>
        <div className="flex gap-2">
          <div className="border-line flex rounded-lg border bg-white p-0.5 text-sm" role="tablist">
            {[
              ['All', false],
              ['Unread', true],
            ].map(([label, value]) => (
              <button
                key={String(label)}
                role="tab"
                aria-selected={unreadOnly === value}
                onClick={() => (setUnreadOnly(value as boolean), setPage(1))}
                className={'rounded-md px-3 py-1.5 ' + (unreadOnly === value ? 'bg-brand-50 text-brand-600 font-semibold' : 'text-muted')}
              >
                {label as string}
              </button>
            ))}
          </div>
          <button className={secondaryButton + ' py-1.5'} onClick={markAll}>
            <CheckCheck className="size-4" /> Mark all read
          </button>
        </div>
      </div>

      <ErrorBanner message={error} />
      {loading && !data ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading…
        </div>
      ) : data && data.items.length === 0 ? (
        <EmptyState>
          <Bell className="mx-auto mb-2 size-6" />
          {unreadOnly ? 'No unread notifications.' : 'No notifications yet.'}
        </EmptyState>
      ) : (
        data && (
          <>
            <ul className="divide-line border-line divide-y rounded-xl border bg-white">
              {data.items.map((n) => (
                <li key={n.id}>
                  <button
                    onClick={() => open(n)}
                    className={'flex w-full gap-3 px-4 py-3.5 text-left hover:bg-slate-50 ' + (n.isRead ? '' : 'bg-brand-50/40')}
                  >
                    <span className={'mt-2 size-2 shrink-0 rounded-full ' + (n.isRead ? 'bg-transparent' : 'bg-brand-500')} />
                    <span className="min-w-0 flex-1">
                      <span className={'block ' + (n.isRead ? '' : 'font-semibold')}>{n.title}</span>
                      {n.body && <span className="text-muted block text-sm">{n.body}</span>}
                    </span>
                    <span className="text-muted shrink-0 text-xs">{formatDateTime(n.createdAtUtc)}</span>
                  </button>
                </li>
              ))}
            </ul>
            <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />
          </>
        )
      )}
    </div>
  )
}
