import { useEffect, useState } from 'react'
import { ChevronDown, Loader2, Search } from 'lucide-react'
import { adminApi, type AuditItem, type LoginItem, type Paged } from '../../lib/api'
import { Badge, EmptyState, ErrorBanner, Pagination } from '../../components/ui'
import { inputClass } from '../../components/styles'
import { actionLabel, deviceLabel, failureLabel, formatDateTime } from '../../lib/format'

function DateRange(props: { from: string; to: string; onChange: (from: string, to: string) => void }) {
  return (
    <div className="flex gap-2">
      <input type="date" aria-label="From date" className={inputClass + ' lg:w-40'} value={props.from} onChange={(e) => props.onChange(e.target.value, props.to)} />
      <input type="date" aria-label="To date" className={inputClass + ' lg:w-40'} value={props.to} onChange={(e) => props.onChange(props.from, e.target.value)} />
    </div>
  )
}

/**
 * Loads one page of results for the current filters. `filterKey` changes whenever a filter changes;
 * the page then falls back to 1 (derived during render, no extra effect).
 */
function usePaged<T>(fetcher: (page: number) => Promise<Paged<T>>, filterKey: string) {
  const [pageState, setPageState] = useState({ key: filterKey, page: 1 })
  const page = pageState.key === filterKey ? pageState.page : 1
  const [result, setResult] = useState<{ for: string; data: Paged<T> | null; error: string | null }>({
    for: '',
    data: null,
    error: null,
  })
  const want = `${filterKey}|${page}`

  useEffect(() => {
    let alive = true
    const t = setTimeout(() => {
      fetcher(page)
        .then((data) => alive && setResult({ for: want, data, error: null }))
        .catch((e) => alive && setResult((r) => ({ ...r, for: want, error: e instanceof Error ? e.message : 'Could not load.' })))
    }, 250) // debounce while typing
    return () => {
      alive = false
      clearTimeout(t)
    }
    // fetcher is rebuilt every render; `want` captures everything it depends on
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [want])

  return {
    data: result.data,
    error: result.error,
    loading: result.for !== want,
    setPage: (p: number) => setPageState({ key: filterKey, page: p }),
  }
}

function Details({ json }: { json: string | null }) {
  const [open, setOpen] = useState(false)
  if (!json) return <span className="text-muted">—</span>
  let pretty = json
  try {
    pretty = JSON.stringify(JSON.parse(json), null, 2)
  } catch {
    /* keep raw */
  }
  return (
    <div>
      <button className="text-brand-600 inline-flex items-center gap-1 text-xs font-medium" onClick={() => setOpen((o) => !o)}>
        {open ? 'Hide' : 'Show'} details <ChevronDown className={'size-3 transition ' + (open ? 'rotate-180' : '')} />
      </button>
      {open && <pre className="mt-2 max-w-md overflow-x-auto rounded-lg bg-slate-50 p-2 text-xs">{pretty}</pre>}
    </div>
  )
}

export function AuditTab() {
  const [search, setSearch] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const { data, error, loading, setPage } = usePaged<AuditItem>((page) => adminApi.auditLogs({ search, from, to, page }), JSON.stringify([search, from, to]))

  return (
    <div>
      <div className="mb-4 flex flex-col gap-3 lg:flex-row">
        <div className="relative min-w-0 flex-1 lg:min-w-64">
          <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
          <input className={inputClass + ' pl-9'} placeholder="Search user, action or record" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <DateRange from={from} to={to} onChange={(f, t) => (setFrom(f), setTo(t))} />
      </div>
      <p className="text-muted mb-3 text-xs">Audit records are permanent: nobody, including administrators, can edit or delete them.</p>
      <ErrorBanner message={error} />
      {loading && !data ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading…
        </div>
      ) : data && data.items.length === 0 ? (
        <EmptyState>No audit records match.</EmptyState>
      ) : (
        data && (
          <>
            <ul className="divide-line border-line divide-y rounded-xl border bg-white">
              {data.items.map((a) => (
                <li key={a.id} className="grid gap-1 px-4 py-3 text-sm lg:grid-cols-[10rem_minmax(0,1.2fr)_minmax(0,1fr)_minmax(0,1fr)] lg:items-start lg:gap-4">
                  <span className="text-muted">{formatDateTime(a.occurredAtUtc)}</span>
                  <span>
                    <span className="font-medium">{actionLabel(a.action)}</span>
                    {a.entity && (
                      <span className="text-muted">
                        {' '}
                        · {a.entity} {a.entityId?.slice(0, 8)}
                      </span>
                    )}
                  </span>
                  <span className="text-muted block truncate" title={a.userName ?? undefined}>{a.userName ?? 'System'}</span>
                  <Details json={a.details} />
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

export function LoginHistoryTab() {
  const [search, setSearch] = useState('')
  const [result, setResult] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const { data, error, loading, setPage } = usePaged<LoginItem>(
    (page) => adminApi.loginHistory({ search, succeeded: result === '' ? undefined : result === 'ok', from, to, page }),
    JSON.stringify([search, result, from, to]),
  )

  return (
    <div>
      <div className="mb-4 flex flex-col gap-3 lg:flex-row">
        <div className="relative min-w-0 flex-1 lg:min-w-64">
          <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
          <input className={inputClass + ' pl-9'} placeholder="Search username or email" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <select className={inputClass + ' lg:w-40'} value={result} onChange={(e) => setResult(e.target.value)} aria-label="Filter by result">
          <option value="">All attempts</option>
          <option value="ok">Successful</option>
          <option value="fail">Failed</option>
        </select>
        <DateRange from={from} to={to} onChange={(f, t) => (setFrom(f), setTo(t))} />
      </div>
      <ErrorBanner message={error} />
      {loading && !data ? (
        <div className="text-muted flex items-center gap-2 p-6 text-sm">
          <Loader2 className="size-4 animate-spin" /> Loading…
        </div>
      ) : data && data.items.length === 0 ? (
        <EmptyState>No sign-in attempts match.</EmptyState>
      ) : (
        data && (
          <>
            <ul className="divide-line border-line divide-y rounded-xl border bg-white">
              {data.items.map((l) => (
                <li key={l.id} className="grid gap-1 px-4 py-3 text-sm lg:grid-cols-[10rem_minmax(0,1.6fr)_9rem_minmax(0,1fr)] lg:items-center lg:gap-4">
                  <span className="text-muted">{formatDateTime(l.occurredAtUtc)}</span>
                  <span className="block truncate font-medium" title={l.userNameAttempted}>{l.userNameAttempted}</span>
                  <span>
                    {l.succeeded ? <Badge tone="green">Signed in</Badge> : <Badge tone="red">{failureLabel(l.failureReason) || 'Failed'}</Badge>}
                  </span>
                  <span className="text-muted text-xs">
                    {deviceLabel(l.userAgent)}
                    {l.ipAddress ? ` · ${l.ipAddress}` : ''}
                  </span>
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
