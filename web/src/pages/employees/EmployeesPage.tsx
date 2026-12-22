import { useEffect, useState } from 'react'
import { Link, Route, Routes, useNavigate } from 'react-router-dom'
import { FileSpreadsheet, Loader2, Mail, Phone, Search, UserPlus } from 'lucide-react'
import { employeesApi, orgApi, type Department, type EmployeeListItem, type Paged } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { EmptyState, ErrorBanner, Pagination } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { EmployeeForm } from './EmployeeForm'
import { EmployeeProfilePage } from './EmployeeProfilePage'
import { ImportPage } from './ImportPage'
import { StatusBadge } from './ProfileView'
import { initials } from '../../lib/employeeOptions'

function Directory() {
  const { user } = useAuth()
  const canRead = user?.permissions.includes('employees.read') ?? false
  const canManage = user?.permissions.includes('employees.manage') ?? false
  const navigate = useNavigate()
  const [data, setData] = useState<Paged<EmployeeListItem> | null>(null)
  const [departments, setDepartments] = useState<Department[]>([])
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [status, setStatus] = useState('current')
  const [page, setPage] = useState(1)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    let live = true
    const t = setTimeout(() => {
      employeesApi
        .list({ search, departmentId, status: canRead ? status : undefined, page, pageSize: 24 })
        .then((d) => live && (setData(d), setError(null)))
        .catch((err) => live && setError(err instanceof Error ? err.message : 'Could not load employees.'))
    }, 250) // small debounce while typing
    return () => {
      live = false
      clearTimeout(t)
    }
  }, [search, departmentId, status, page, canRead])

  useEffect(() => {
    orgApi
      .departments()
      .then(setDepartments)
      .catch(() => setDepartments([]))
  }, [])

  return (
    <div className="mx-auto max-w-7xl p-4 lg:p-8">
      <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
        <div>
          <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">People</p>
          <h2 className="mt-1 text-2xl font-bold">Employees</h2>
        </div>
        {canManage && (
          <div className="flex gap-2">
            <Link to="/employees/import" className={secondaryButton}>
              <FileSpreadsheet className="size-4" /> Import from Excel
            </Link>
            <Link to="/employees/new" className={primaryButton}>
              <UserPlus className="size-4" /> Add employee
            </Link>
          </div>
        )}
      </div>

      <div className="mb-4 flex flex-col gap-3 lg:flex-row">
        <div className="relative flex-1">
          <Search className="text-muted pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2" />
          <input
            className={inputClass + ' pl-9'}
            placeholder="Search name, code or email"
            value={search}
            onChange={(e) => (setSearch(e.target.value), setPage(1))}
          />
        </div>
        <div className="flex gap-2">
          <select className={inputClass + ' lg:w-52'} value={departmentId} onChange={(e) => (setDepartmentId(e.target.value), setPage(1))} aria-label="Department">
            <option value="">All departments</option>
            {departments.map((d) => (
              <option key={d.id} value={d.id}>
                {d.name}
              </option>
            ))}
          </select>
          {canRead && (
            <select className={inputClass + ' lg:w-40'} value={status} onChange={(e) => (setStatus(e.target.value), setPage(1))} aria-label="Status">
              <option value="current">Current staff</option>
              <option value="Active">Active</option>
              <option value="OnNotice">On notice</option>
              <option value="Exited">Left</option>
              <option value="all">Everyone</option>
            </select>
          )}
        </div>
      </div>

      <ErrorBanner message={error} />

      {!data ? (
        !error && (
          <div className="text-muted flex items-center gap-2 p-6 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading employees…
          </div>
        )
      ) : data.items.length === 0 ? (
        <EmptyState>
          {search || departmentId ? 'No employees match these filters.' : 'No employees yet.'}
          {canManage && !search && !departmentId && ' Add them one by one, or import everyone from Excel.'}
        </EmptyState>
      ) : (
        <>
          <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {data.items.map((p) => (
              <li key={p.id}>
                <div
                  role={canRead ? 'button' : undefined}
                  tabIndex={canRead ? 0 : undefined}
                  onClick={() => canRead && navigate(`/employees/${p.id}`)}
                  onKeyDown={(e) => canRead && e.key === 'Enter' && navigate(`/employees/${p.id}`)}
                  className={
                    'border-line flex h-full gap-3 rounded-xl border bg-white p-4 ' +
                    (canRead ? 'hover:border-brand-500 cursor-pointer transition' : '') +
                    (p.status === 'Exited' ? ' opacity-60' : '')
                  }
                >
                  <div className="bg-brand-gradient flex size-11 shrink-0 items-center justify-center rounded-xl font-semibold text-white">
                    {initials(p.fullName)}
                  </div>
                  <div className="min-w-0 flex-1">
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="truncate font-semibold">{p.fullName}</span>
                      {p.status !== 'Active' && <StatusBadge status={p.status} />}
                    </div>
                    <div className="text-muted truncate text-xs">
                      {p.employeeCode}
                      {p.designation && ` · ${p.designation}`}
                      {p.department && ` · ${p.department}`}
                    </div>
                    <div className="mt-2 space-y-0.5 text-xs">
                      {p.workEmail && (
                        <a href={`mailto:${p.workEmail}`} onClick={(e) => e.stopPropagation()} className="text-brand-600 flex items-center gap-1.5 truncate hover:underline">
                          <Mail className="size-3.5 shrink-0" /> {p.workEmail}
                        </a>
                      )}
                      {p.phone && (
                        <a href={`tel:${p.phone}`} onClick={(e) => e.stopPropagation()} className="text-brand-600 flex items-center gap-1.5 hover:underline">
                          <Phone className="size-3.5 shrink-0" /> {p.phone}
                        </a>
                      )}
                    </div>
                  </div>
                </div>
              </li>
            ))}
          </ul>
          <Pagination page={data.page} pageSize={data.pageSize} total={data.total} onPage={setPage} />
        </>
      )}
    </div>
  )
}

export function EmployeesPage() {
  return (
    <Routes>
      <Route index element={<Directory />} />
      <Route path="new" element={<EmployeeForm />} />
      <Route path="import" element={<ImportPage />} />
      <Route path=":id" element={<EmployeeProfilePage />} />
      <Route path=":id/edit" element={<EmployeeForm />} />
    </Routes>
  )
}
