import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { Bell, CheckCheck, Loader2 } from 'lucide-react'
import { notificationsApi, type NotificationItem } from '../lib/api'
import { timeAgo } from '../lib/format'
import { NOTIFICATIONS_CHANGED } from '../lib/notificationEvents'


export function NotificationBell() {
  const navigate = useNavigate()
  const [count, setCount] = useState(0)
  const [open, setOpen] = useState(false)
  const [items, setItems] = useState<NotificationItem[] | null>(null)
  const panel = useRef<HTMLDivElement>(null)

  const refreshCount = useCallback(() => {
    notificationsApi
      .unreadCount()
      .then((r) => setCount(r.count))
      .catch(() => {
        /* offline or signed out: keep the last count */
      })
  }, [])

  // Count on load, every minute, when the window regains focus, and after reads elsewhere
  useEffect(() => {
    refreshCount()
    const timer = setInterval(refreshCount, 60_000)
    window.addEventListener('focus', refreshCount)
    window.addEventListener(NOTIFICATIONS_CHANGED, refreshCount)
    return () => {
      clearInterval(timer)
      window.removeEventListener('focus', refreshCount)
      window.removeEventListener(NOTIFICATIONS_CHANGED, refreshCount)
    }
  }, [refreshCount])

  // Close when clicking outside the panel or pressing Escape
  useEffect(() => {
    if (!open) return
    const onClick = (e: MouseEvent) => panel.current && !panel.current.contains(e.target as Node) && setOpen(false)
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && setOpen(false)
    document.addEventListener('mousedown', onClick)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('mousedown', onClick)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  function toggle() {
    if (open) return setOpen(false)
    setOpen(true)
    setItems(null)
    notificationsApi
      .list({ pageSize: 8 })
      .then((r) => setItems(r.items))
      .catch(() => setItems([]))
  }

  async function openItem(n: NotificationItem) {
    setOpen(false)
    if (!n.isRead) {
      await notificationsApi.markRead(n.id).catch(() => {})
      refreshCount()
    }
    if (n.link) navigate(n.link)
  }

  async function markAll() {
    await notificationsApi.markAllRead().catch(() => {})
    setItems((list) => list?.map((n) => ({ ...n, isRead: true })) ?? null)
    setCount(0)
  }

  return (
    <div className="relative" ref={panel}>
      <button
        onClick={toggle}
        aria-label={count > 0 ? `Notifications, ${count} unread` : 'Notifications'}
        aria-expanded={open}
        className="text-muted hover:text-ink relative rounded-lg p-2"
      >
        <Bell className="size-5" />
        {count > 0 && (
          <span className="bg-button-gradient absolute top-1 right-1 grid min-w-4 place-items-center rounded-full px-1 text-[10px] leading-4 font-bold text-white">
            {count > 99 ? '99+' : count}
          </span>
        )}
      </button>

      {open && (
        <div className="border-line absolute right-0 z-40 mt-2 w-80 max-w-[calc(100vw-1.5rem)] overflow-hidden rounded-xl border bg-white shadow-xl">
          <div className="border-line flex items-center justify-between border-b px-4 py-3">
            <span className="font-semibold">Notifications</span>
            {count > 0 && (
              <button onClick={markAll} className="text-brand-600 inline-flex items-center gap-1 text-xs font-medium">
                <CheckCheck className="size-4" /> Mark all read
              </button>
            )}
          </div>
          <div className="max-h-96 overflow-y-auto">
            {items === null ? (
              <div className="text-muted flex items-center gap-2 p-4 text-sm">
                <Loader2 className="size-4 animate-spin" /> Loading…
              </div>
            ) : items.length === 0 ? (
              <p className="text-muted p-6 text-center text-sm">You're all caught up.</p>
            ) : (
              <ul className="divide-line divide-y">
                {items.map((n) => (
                  <li key={n.id}>
                    <button
                      onClick={() => openItem(n)}
                      className={'flex w-full gap-3 px-4 py-3 text-left hover:bg-slate-50 ' + (n.isRead ? '' : 'bg-brand-50/50')}
                    >
                      <span className={'mt-1.5 size-2 shrink-0 rounded-full ' + (n.isRead ? 'bg-transparent' : 'bg-brand-500')} />
                      <span className="min-w-0">
                        <span className={'block text-sm ' + (n.isRead ? '' : 'font-semibold')}>{n.title}</span>
                        {n.body && <span className="text-muted line-clamp-2 block text-xs">{n.body}</span>}
                        <span className="text-muted mt-0.5 block text-[11px]">{timeAgo(n.createdAtUtc)}</span>
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </div>
          <Link
            to="/notifications"
            onClick={() => setOpen(false)}
            className="border-line text-brand-600 block border-t px-4 py-2.5 text-center text-sm font-medium hover:bg-slate-50"
          >
            See all notifications
          </Link>
        </div>
      )}
    </div>
  )
}
