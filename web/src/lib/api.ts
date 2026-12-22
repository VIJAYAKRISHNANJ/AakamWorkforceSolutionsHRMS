// Thin wrapper around fetch for the Aakam HRMS API (/api/v1).

const API_BASE = (import.meta.env.VITE_API_URL ?? '') + '/api/v1'

export type Role =
  | 'SuperAdmin'
  | 'CompanyAdmin'
  | 'HRAdmin'
  | 'Recruiter'
  | 'PayrollAdmin'
  | 'Manager'
  | 'Employee'
  | 'ClientUser'

export interface CurrentUser {
  id: string
  name: string
  email: string
  roles: Role[]
  permissions: string[]
  tenantName: string
  mustChangePassword: boolean
}

export interface LoginResponse {
  accessToken: string
  expiresAt: string
  user: CurrentUser
}

export class ApiError extends Error {
  status: number
  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

const TOKEN_KEY = 'aakam.token'

export const tokenStore = {
  get: () => localStorage.getItem(TOKEN_KEY),
  set: (t: string) => localStorage.setItem(TOKEN_KEY, t),
  clear: () => localStorage.removeItem(TOKEN_KEY),
}

/** Called when a signed-in request comes back 401 (session expired or revoked). */
let onUnauthorized: (() => void) | null = null
export function setUnauthorizedHandler(handler: (() => void) | null) {
  onUnauthorized = handler
}

export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await send(path, init)
  return (res.status === 204 ? undefined : await res.json()) as T
}

/** For file downloads and previews: the response body as a Blob, sent with the sign-in token. */
export async function apiBlob(path: string): Promise<Blob> {
  return (await send(path, {})).blob()
}

async function send(path: string, init: RequestInit): Promise<Response> {
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  // FormData (file uploads) sets its own multipart Content-Type with the boundary
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  const token = tokenStore.get()
  if (token) headers.set('Authorization', `Bearer ${token}`)

  let res: Response
  try {
    res = await fetch(API_BASE + path, { ...init, headers })
  } catch {
    throw new ApiError('Cannot reach the server. Check your internet connection or try again shortly.', 0)
  }

  if (!res.ok) {
    if (res.status === 401 && token && !path.startsWith('/auth/login')) onUnauthorized?.()
    let message = `Request failed (${res.status})`
    if (res.status === 429) message = 'Too many attempts. Please wait a minute and try again.'
    try {
      const body = await res.json()
      message = body.detail ?? body.title ?? body.message ?? message
    } catch {
      // A 5xx without a JSON body comes from a proxy or gateway, not the API: the API is down or unreachable
      if (res.status >= 500) message = 'The server is not responding. Please try again in a few minutes.'
    }
    throw new ApiError(message, res.status)
  }
  return res
}

export const authApi = {
  login: (username: string, password: string) =>
    apiFetch<LoginResponse>('/auth/login', { method: 'POST', body: JSON.stringify({ username, password }) }),
  me: () => apiFetch<CurrentUser>('/auth/me'),
  changePassword: (currentPassword: string, newPassword: string) =>
    apiFetch<LoginResponse>('/auth/change-password', {
      method: 'POST',
      body: JSON.stringify({ currentPassword, newPassword }),
    }),
  logout: () => apiFetch<void>('/auth/logout', { method: 'POST' }),
  forgotPassword: (email: string) =>
    apiFetch<{ message: string }>('/auth/forgot-password', { method: 'POST', body: JSON.stringify({ email }) }),
  resetPassword: (email: string, token: string, newPassword: string) =>
    apiFetch<{ message: string }>('/auth/reset-password', {
      method: 'POST',
      body: JSON.stringify({ email, token, newPassword }),
    }),
}

// ---------- Notifications (bell) ----------

export interface NotificationItem {
  id: number
  kind: string
  title: string
  body: string | null
  link: string | null
  createdAtUtc: string
  isRead: boolean
}

export const notificationsApi = {
  list: (f: { unreadOnly?: boolean; page?: number; pageSize?: number } = {}) =>
    apiFetch<Paged<NotificationItem>>('/notifications' + qs(f)),
  unreadCount: () => apiFetch<{ count: number }>('/notifications/unread-count'),
  markRead: (id: number) => apiFetch<void>(`/notifications/${id}/read`, { method: 'POST' }),
  markAllRead: () => apiFetch<void>('/notifications/read-all', { method: 'POST' }),
}

// ---------- Admin: users, roles, audit (Phase 2) ----------

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export interface UserListItem {
  id: string
  fullName: string
  email: string
  roles: Role[]
  isActive: boolean
  isLockedOut: boolean
  mustChangePassword: boolean
  lastLoginAtUtc: string | null
  createdAtUtc: string
}

export interface TempPasswordResponse {
  user: UserListItem
  temporaryPassword: string
  emailed: boolean
}

export interface RoleInfo {
  id: string
  name: Role
  description: string | null
  isSystem: boolean
  editable: boolean
  userCount: number
  permissions: string[]
}

export interface PermissionInfo {
  key: string
  module: string
  label: string
}

export interface AuditItem {
  id: number
  occurredAtUtc: string
  userName: string | null
  action: string
  entity: string | null
  entityId: string | null
  details: string | null
  ipAddress: string | null
}

export interface LoginItem {
  id: number
  occurredAtUtc: string
  userNameAttempted: string
  succeeded: boolean
  failureReason: string | null
  ipAddress: string | null
  userAgent: string | null
}

function qs(params: Record<string, string | number | boolean | undefined | null>) {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') p.set(k, String(v))
  const q = p.toString()
  return q ? '?' + q : ''
}

export const adminApi = {
  listUsers: (f: { search?: string; role?: string; status?: string; page?: number; pageSize?: number }) =>
    apiFetch<Paged<UserListItem>>('/users' + qs(f)),
  createUser: (fullName: string, email: string, roles: string[], sendEmail: boolean) =>
    apiFetch<TempPasswordResponse>('/users', { method: 'POST', body: JSON.stringify({ fullName, email, roles, sendEmail }) }),
  updateUser: (id: string, fullName: string, roles: string[], isActive: boolean) =>
    apiFetch<UserListItem>(`/users/${id}`, { method: 'PUT', body: JSON.stringify({ fullName, roles, isActive }) }),
  unlockUser: (id: string) => apiFetch<UserListItem>(`/users/${id}/unlock`, { method: 'POST' }),
  resetPassword: (id: string, sendEmail: boolean) =>
    apiFetch<TempPasswordResponse>(`/users/${id}/reset-password${sendEmail ? '?sendEmail=true' : ''}`, { method: 'POST' }),

  listRoles: () => apiFetch<{ roles: RoleInfo[]; allPermissions: PermissionInfo[] }>('/roles'),
  setRolePermissions: (id: string, permissions: string[]) =>
    apiFetch<{ roles: RoleInfo[]; allPermissions: PermissionInfo[] }>(`/roles/${id}/permissions`, {
      method: 'PUT',
      body: JSON.stringify({ permissions }),
    }),

  auditLogs: (f: { search?: string; action?: string; from?: string; to?: string; page?: number }) =>
    apiFetch<Paged<AuditItem>>('/audit-logs' + qs(f)),
  loginHistory: (f: { search?: string; succeeded?: boolean; from?: string; to?: string; page?: number }) =>
    apiFetch<Paged<LoginItem>>('/login-history' + qs(f)),
}

// ---------- Company setup (MVP Step 2) ----------

export interface CompanyProfile {
  legalName: string
  displayName: string | null
  addressLine1: string | null
  addressLine2: string | null
  city: string | null
  state: string | null
  pincode: string | null
  country: string
  phone: string | null
  email: string | null
  website: string | null
  pan: string | null
  tan: string | null
  gstin: string | null
  pfRegistrationNo: string | null
  esiRegistrationNo: string | null
  financialYearStartMonth: number
  logoDataUrl: string | null
  updatedAtUtc: string | null
}

export type CompanyUpdate = Omit<CompanyProfile, 'logoDataUrl' | 'updatedAtUtc'>

export interface Department {
  id: string
  code: string
  name: string
  description: string | null
  isActive: boolean
}

export interface Designation {
  id: string
  name: string
  description: string | null
  isActive: boolean
}

export type HolidayType = 'Public' | 'Optional'

export interface Holiday {
  id: string
  /** yyyy-mm-dd */
  date: string
  name: string
  type: HolidayType
}

export const orgApi = {
  getCompany: () => apiFetch<CompanyProfile>('/company'),
  updateCompany: (c: CompanyUpdate) => apiFetch<CompanyProfile>('/company', { method: 'PUT', body: JSON.stringify(c) }),
  setLogo: (dataUrl: string | null) => apiFetch<CompanyProfile>('/company/logo', { method: 'PUT', body: JSON.stringify({ dataUrl }) }),

  departments: (includeInactive = false) => apiFetch<Department[]>('/departments' + qs({ includeInactive: includeInactive || undefined })),
  saveDepartment: (d: { id?: string; code: string; name: string; description: string; isActive: boolean }) =>
    apiFetch<Department>(d.id ? `/departments/${d.id}` : '/departments', { method: d.id ? 'PUT' : 'POST', body: JSON.stringify(d) }),

  designations: (includeInactive = false) => apiFetch<Designation[]>('/designations' + qs({ includeInactive: includeInactive || undefined })),
  saveDesignation: (d: { id?: string; name: string; description: string; isActive: boolean }) =>
    apiFetch<Designation>(d.id ? `/designations/${d.id}` : '/designations', { method: d.id ? 'PUT' : 'POST', body: JSON.stringify(d) }),

  holidays: (year: number) => apiFetch<Holiday[]>('/holidays' + qs({ year })),
  saveHoliday: (h: { id?: string; date: string; name: string; type: HolidayType }) =>
    apiFetch<Holiday>(h.id ? `/holidays/${h.id}` : '/holidays', { method: h.id ? 'PUT' : 'POST', body: JSON.stringify(h) }),
  deleteHoliday: (id: string) => apiFetch<void>(`/holidays/${id}`, { method: 'DELETE' }),
}

// ---------- Employees (MVP Step 3) ----------

export type EmploymentType = 'Permanent' | 'Probation' | 'Contract' | 'Intern'
export type EmployeeStatus = 'Active' | 'OnNotice' | 'Exited'

export interface EmployeeListItem {
  id: string
  employeeCode: string
  fullName: string
  department: string | null
  designation: string | null
  workEmail: string | null
  phone: string | null
  status: EmployeeStatus
  hasAccount: boolean
}

/** The fields the Add / Edit form sends (dates as yyyy-mm-dd). */
export interface EmployeeInput {
  employeeCode: string | null
  firstName: string
  lastName: string | null
  gender: string | null
  dateOfBirth: string | null
  maritalStatus: string | null
  bloodGroup: string | null
  workEmail: string | null
  personalEmail: string | null
  phone: string | null
  alternatePhone: string | null
  currentAddress: string | null
  permanentAddress: string | null
  departmentId: string | null
  designationId: string | null
  managerId: string | null
  dateOfJoining: string | null
  employmentType: EmploymentType
  status: EmployeeStatus
  exitDate: string | null
  workLocation: string | null
  bankName: string | null
  bankAccountNumber: string | null
  bankIfsc: string | null
  pan: string | null
  uan: string | null
  esiNumber: string | null
  emergencyContactName: string | null
  emergencyContactRelation: string | null
  emergencyContactPhone: string | null
}

export interface Employee extends Omit<EmployeeInput, 'dateOfJoining'> {
  id: string
  employeeCode: string
  fullName: string
  dateOfJoining: string
  departmentName: string | null
  designationName: string | null
  managerName: string | null
  userId: string | null
  accountEmail: string | null
  accountActive: boolean | null
  createdAtUtc: string
  updatedAtUtc: string | null
}

export type MyProfileUpdate = Pick<
  EmployeeInput,
  | 'phone'
  | 'alternatePhone'
  | 'personalEmail'
  | 'currentAddress'
  | 'permanentAddress'
  | 'maritalStatus'
  | 'bloodGroup'
  | 'emergencyContactName'
  | 'emergencyContactRelation'
  | 'emergencyContactPhone'
>

export interface EmployeeDocument {
  id: string
  category: string
  fileName: string
  contentType: string
  sizeBytes: number
  note: string | null
  uploadedAtUtc: string
  uploadedByName: string | null
}

export interface ImportRow {
  row: number
  employeeCode: string | null
  name: string | null
  errors: string[]
}

export interface ImportResult {
  imported: boolean
  total: number
  valid: number
  rows: ImportRow[]
}

export const employeesApi = {
  list: (f: { search?: string; departmentId?: string; status?: string; page?: number; pageSize?: number }) =>
    apiFetch<Paged<EmployeeListItem>>('/employees' + qs(f)),
  get: (id: string) => apiFetch<Employee>(`/employees/${id}`),
  create: (e: EmployeeInput) => apiFetch<Employee>('/employees', { method: 'POST', body: JSON.stringify(e) }),
  update: (id: string, e: EmployeeInput) => apiFetch<Employee>(`/employees/${id}`, { method: 'PUT', body: JSON.stringify(e) }),

  mine: () => apiFetch<Employee>('/employees/me'),
  updateMine: (u: MyProfileUpdate) => apiFetch<Employee>('/employees/me', { method: 'PUT', body: JSON.stringify(u) }),

  linkableUsers: () => apiFetch<{ id: string; fullName: string; email: string }[]>('/employees/linkable-users'),
  createAccount: (id: string, sendEmail: boolean) =>
    apiFetch<TempPasswordResponse>(`/employees/${id}/account`, { method: 'POST', body: JSON.stringify({ sendEmail }) }),
  linkAccount: (id: string, linkUserId: string) =>
    apiFetch<Employee>(`/employees/${id}/account`, { method: 'POST', body: JSON.stringify({ linkUserId }) }),
  unlinkAccount: (id: string) => apiFetch<Employee>(`/employees/${id}/account`, { method: 'DELETE' }),

  documentCategories: () => apiFetch<string[]>('/employees/document-categories'),
  documents: (id: string) => apiFetch<EmployeeDocument[]>(`/employees/${id}/documents`),
  uploadDocument: (id: string, file: File, category: string, note: string) => {
    const form = new FormData()
    form.append('file', file)
    form.append('category', category)
    if (note) form.append('note', note)
    return apiFetch<EmployeeDocument>(`/employees/${id}/documents`, { method: 'POST', body: form })
  },
  documentFile: (docId: string) => apiBlob(`/employees/documents/${docId}/file`),
  deleteDocument: (docId: string) => apiFetch<void>(`/employees/documents/${docId}`, { method: 'DELETE' }),

  importTemplate: () => apiBlob('/employees/import/template'),
  importFile: (file: File, dryRun: boolean) => {
    const form = new FormData()
    form.append('file', file)
    return apiFetch<ImportResult>(`/employees/import?dryRun=${dryRun}`, { method: 'POST', body: form })
  },
}

// ---------- Attendance (MVP Step 4) ----------

export type DayStatus =
  | 'Present'
  | 'HalfDay'
  | 'Absent'
  | 'MissedPunch'
  | 'InProgress'
  | 'NotCheckedIn'
  | 'Holiday'
  | 'WeeklyOff'
  | 'Upcoming'
  | 'NotEmployed'
  | 'Leave'
  | 'UnpaidLeave'
  | 'HalfDayLeave'

export interface DayResult {
  date: string
  status: DayStatus
  code: string
  late: boolean
  workedMinutes: number
  /** HH:mm:ss office time */
  checkIn: string | null
  checkOut: string | null
  isCorrected: boolean
  holidayName: string | null
  leaveCode: string | null
  payable: number
}

export interface MonthSummary {
  present: number
  halfDays: number
  absent: number
  missedPunches: number
  late: number
  holidays: number
  weeklyOffs: number
  payableDays: number
  workedMinutes: number
  paidLeave: number
  unpaidLeave: number
}

export interface AttendanceSettings {
  shiftStart: string
  shiftEnd: string
  graceMinutes: number
  fullDayMinutes: number
  halfDayMinutes: number
  weeklyOffDays: string[]
  offSaturdays: number[]
  timeZoneId: string
}

export interface AttendanceToday {
  date: string
  serverTimeUtc: string
  employeeId: string
  employeeName: string
  day: DayResult
  locationAtCheckIn: boolean
  locationAtCheckOut: boolean
  settings: AttendanceSettings
}

export interface AttendanceMonth {
  year: number
  month: number
  locked: boolean
  days: DayResult[]
  summary: MonthSummary
}

export interface TeamMemberToday {
  employeeId: string
  employeeCode: string
  name: string
  department: string | null
  day: DayResult
}

export interface Correction {
  id: string
  employeeId: string
  employeeCode: string
  employeeName: string
  date: string
  checkIn: string | null
  checkOut: string | null
  currentCheckIn: string | null
  currentCheckOut: string | null
  reason: string
  status: 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'
  requestedAtUtc: string
  decidedByName: string | null
  decidedAtUtc: string | null
  decisionNote: string | null
}

export interface Register {
  year: number
  month: number
  locked: boolean
  days: { date: string; weekday: string; holidayName: string | null; weeklyOff: boolean }[]
  rows: {
    employeeId: string
    employeeCode: string
    name: string
    department: string | null
    days: { code: string; late: boolean }[]
    summary: MonthSummary
  }[]
}

export interface MonthLock {
  year: number
  month: number
  lockedAtUtc: string
  lockedByName: string | null
}

export interface Location {
  latitude: number
  longitude: number
  accuracyMeters: number
}

export const attendanceApi = {
  settings: () => apiFetch<AttendanceSettings>('/attendance/settings'),
  saveSettings: (s: AttendanceSettings) => apiFetch<AttendanceSettings>('/attendance/settings', { method: 'PUT', body: JSON.stringify(s) }),

  today: () => apiFetch<AttendanceToday>('/attendance/today'),
  checkIn: (loc: Location | null) => apiFetch<AttendanceToday>('/attendance/check-in', { method: 'POST', body: JSON.stringify(loc ?? {}) }),
  checkOut: (loc: Location | null) => apiFetch<AttendanceToday>('/attendance/check-out', { method: 'POST', body: JSON.stringify(loc ?? {}) }),
  myMonth: (year: number, month: number) => apiFetch<AttendanceMonth>('/attendance/my' + qs({ year, month })),
  team: () => apiFetch<TeamMemberToday[]>('/attendance/team'),

  requestCorrection: (c: { date: string; checkIn: string | null; checkOut: string | null; reason: string }) =>
    apiFetch<Correction>('/attendance/corrections', { method: 'POST', body: JSON.stringify(c) }),
  myCorrections: () => apiFetch<Correction[]>('/attendance/corrections/mine'),
  pendingCorrections: () => apiFetch<Correction[]>('/attendance/corrections/pending'),
  decide: (id: string, approve: boolean, note: string) =>
    apiFetch<Correction>(`/attendance/corrections/${id}/decide`, { method: 'POST', body: JSON.stringify({ approve, note }) }),
  cancelCorrection: (id: string) => apiFetch<void>(`/attendance/corrections/${id}`, { method: 'DELETE' }),

  editRecord: (r: { employeeId: string; date: string; checkIn: string | null; checkOut: string | null }) =>
    apiFetch<void>('/attendance/records', { method: 'PUT', body: JSON.stringify(r) }),
  register: (year: number, month: number) => apiFetch<Register>('/attendance/register' + qs({ year, month })),
  exportRegister: (year: number, month: number) => apiBlob('/attendance/register/export' + qs({ year, month })),

  locks: () => apiFetch<MonthLock[]>('/attendance/locks'),
  lock: (year: number, month: number) => apiFetch<void>('/attendance/locks', { method: 'POST', body: JSON.stringify({ year, month }) }),
  unlock: (year: number, month: number) => apiFetch<void>(`/attendance/locks/${year}/${month}`, { method: 'DELETE' }),
}

// ---------- Leave (MVP Step 5) ----------

export interface LeaveType {
  id: string
  code: string
  name: string
  annualQuota: number
  isPaid: boolean
  allowHalfDay: boolean
  isActive: boolean
}

export interface LeaveBalance {
  leaveTypeId: string
  code: string
  name: string
  isPaid: boolean
  /** null for unpaid leave (no limit) */
  allocated: number | null
  used: number
  pending: number
  available: number | null
  isOverride: boolean
}

export interface EmployeeBalances {
  employeeId: string
  employeeCode: string
  name: string
  department: string | null
  balances: LeaveBalance[]
}

export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'

export interface LeaveRequest {
  id: string
  employeeId: string
  employeeCode: string
  employeeName: string
  leaveTypeId: string
  typeCode: string
  typeName: string
  isPaid: boolean
  fromDate: string
  toDate: string
  halfDay: boolean
  days: number
  reason: string
  status: LeaveStatus
  requestedAtUtc: string
  decidedByName: string | null
  decidedAtUtc: string | null
  decisionNote: string | null
}

export interface LeaveCalendarEntry {
  employeeId: string
  name: string
  department: string | null
  fromDate: string
  toDate: string
  halfDay: boolean
  status: LeaveStatus
  /** Shown only to HR, the manager and the person */
  typeCode: string | null
}

export const leaveApi = {
  types: (includeInactive = false) => apiFetch<LeaveType[]>('/leave/types' + qs({ includeInactive: includeInactive || undefined })),
  saveType: (t: Omit<LeaveType, 'id'> & { id?: string }) =>
    apiFetch<LeaveType>(t.id ? `/leave/types/${t.id}` : '/leave/types', { method: t.id ? 'PUT' : 'POST', body: JSON.stringify(t) }),

  myBalances: (year: number) => apiFetch<LeaveBalance[]>('/leave/balances/mine' + qs({ year })),
  balances: (year: number) => apiFetch<EmployeeBalances[]>('/leave/balances' + qs({ year })),
  setAllocation: (a: { employeeId: string; leaveTypeId: string; year: number; days: number | null; note: string }) =>
    apiFetch<LeaveBalance[]>('/leave/allocations', { method: 'PUT', body: JSON.stringify(a) }),

  preview: (from: string, to: string, halfDay: boolean) =>
    apiFetch<{ days: number; holidays: Holiday[] }>('/leave/preview' + qs({ from, to, halfDay })),
  apply: (r: { leaveTypeId: string; fromDate: string; toDate: string; halfDay: boolean; reason: string }) =>
    apiFetch<LeaveRequest>('/leave/requests', { method: 'POST', body: JSON.stringify(r) }),
  mine: () => apiFetch<LeaveRequest[]>('/leave/requests/mine'),
  pending: () => apiFetch<LeaveRequest[]>('/leave/requests/pending'),
  all: (f: { year: number; status?: string }) => apiFetch<LeaveRequest[]>('/leave/requests' + qs(f)),
  decide: (id: string, approve: boolean, note: string) =>
    apiFetch<LeaveRequest>(`/leave/requests/${id}/decide`, { method: 'POST', body: JSON.stringify({ approve, note }) }),
  cancel: (id: string, note = '') => apiFetch<LeaveRequest>(`/leave/requests/${id}/cancel`, { method: 'POST', body: JSON.stringify({ note }) }),
  calendar: (year: number, month: number) => apiFetch<LeaveCalendarEntry[]>('/leave/calendar' + qs({ year, month })),
}

// ---------- Payroll (MVP Step 6) ----------

export interface PayrollSettings {
  pfEmployeeRate: number
  pfEmployerRate: number
  pfWageCeiling: number
  pfOnFullBasic: boolean
  esiEmployeeRate: number
  esiEmployerRate: number
  esiWageLimit: number
  /** "0:0,25000:200" */
  professionalTaxSlabs: string
}

export interface Salary {
  id: string
  employeeId: string
  effectiveFrom: string
  basic: number
  hra: number
  specialAllowance: number
  otherAllowance: number
  monthlyGross: number
  pfApplicable: boolean
  esiApplicable: boolean
  ptApplicable: boolean
  monthlyTds: number
  note: string | null
  createdAtUtc: string
}

export type SalaryInput = Omit<Salary, 'id' | 'monthlyGross' | 'createdAtUtc'>

export interface EmployeeSalaryRow {
  employeeId: string
  employeeCode: string
  name: string
  department: string | null
  designation: string | null
  status: EmployeeStatus
  current: Salary | null
  upcoming: Salary | null
}

export interface PayrollRun {
  id: string
  year: number
  month: number
  status: 'Draft' | 'Finalized'
  createdAtUtc: string
  calculatedAtUtc: string | null
  finalizedAtUtc: string | null
  finalizedByName: string | null
  employees: number
  totalGross: number
  totalDeductions: number
  totalNet: number
  employerContributions: number
}

export interface Payslip {
  id: string
  runId: string
  employeeId: string
  employeeCode: string
  employeeName: string
  designation: string | null
  department: string | null
  daysInMonth: number
  payableDays: number
  lopDays: number
  basic: number
  hra: number
  specialAllowance: number
  otherAllowance: number
  extraEarnings: number
  gross: number
  pfEmployee: number
  esiEmployee: number
  professionalTax: number
  tds: number
  otherDeductions: number
  totalDeductions: number
  netPay: number
  pfEmployer: number
  esiEmployer: number
  note: string | null
  tdsOverridden: boolean
}

export interface PayrollRunDetail {
  run: PayrollRun
  payslips: Payslip[]
  missingSalary: { employeeId: string; employeeCode: string; name: string }[]
}

export interface MyPayslip {
  id: string
  year: number
  month: number
  gross: number
  totalDeductions: number
  netPay: number
  payableDays: number
  finalizedAtUtc: string | null
}

export const payrollApi = {
  settings: () => apiFetch<PayrollSettings>('/payroll/settings'),
  saveSettings: (s: PayrollSettings) => apiFetch<PayrollSettings>('/payroll/settings', { method: 'PUT', body: JSON.stringify(s) }),

  salaries: () => apiFetch<EmployeeSalaryRow[]>('/payroll/salaries'),
  salaryHistory: (employeeId: string) => apiFetch<Salary[]>(`/payroll/salaries/${employeeId}`),
  saveSalary: (s: SalaryInput) => apiFetch<Salary>('/payroll/salaries', { method: 'POST', body: JSON.stringify(s) }),
  deleteSalary: (id: string) => apiFetch<void>(`/payroll/salaries/${id}`, { method: 'DELETE' }),

  runs: () => apiFetch<PayrollRun[]>('/payroll/runs'),
  createRun: (year: number, month: number) => apiFetch<PayrollRunDetail>('/payroll/runs', { method: 'POST', body: JSON.stringify({ year, month }) }),
  run: (id: string) => apiFetch<PayrollRunDetail>(`/payroll/runs/${id}`),
  recalculate: (id: string) => apiFetch<PayrollRunDetail>(`/payroll/runs/${id}/recalculate`, { method: 'POST' }),
  adjust: (runId: string, payslipId: string, a: { extraEarnings: number; otherDeductions: number; tds: number | null; note: string }) =>
    apiFetch<Payslip>(`/payroll/runs/${runId}/payslips/${payslipId}`, { method: 'PUT', body: JSON.stringify(a) }),
  finalize: (id: string) => apiFetch<PayrollRunDetail>(`/payroll/runs/${id}/finalize`, { method: 'POST' }),
  deleteRun: (id: string) => apiFetch<void>(`/payroll/runs/${id}`, { method: 'DELETE' }),
  exportRun: (id: string) => apiBlob(`/payroll/runs/${id}/export`),

  myPayslips: () => apiFetch<MyPayslip[]>('/payroll/payslips/mine'),
  payslipPdf: (id: string) => apiBlob(`/payroll/payslips/${id}/pdf`),
}

// ---------- Dashboard and reports (MVP Step 7) ----------

export interface Dashboard {
  employeeLinked: boolean
  myPendingLeave: number
  myPendingCorrections: number
  approvalsWaiting: number
  onLeaveToday: { name: string; halfDay: boolean }[]
  upcomingHolidays: Holiday[]
  headcount: {
    active: number
    onNotice: number
    joinedThisMonth: number
    leftThisMonth: number
    byDepartment: { department: string; count: number }[]
  } | null
  attendanceToday: {
    workingDay: boolean
    holidayName: string | null
    expected: number
    checkedIn: number
    notCheckedIn: number
    late: number
    onLeave: number
  } | null
  payroll: { year: number; month: number; status: string; netPay: number; employees: number; missingSalaries: number } | null
  backup: { configured: boolean; lastRunUtc: string | null; ok: boolean; file: string | null; sizeMb: number | null; message: string | null } | null
}

export const dashboardApi = {
  get: () => apiFetch<Dashboard>('/dashboard'),
}

export const reportsApi = {
  employees: (includeLeft: boolean) => apiBlob('/reports/employees' + qs({ includeLeft: includeLeft || undefined })),
  leaveBalances: (year: number) => apiBlob('/reports/leave-balances' + qs({ year })),
}
