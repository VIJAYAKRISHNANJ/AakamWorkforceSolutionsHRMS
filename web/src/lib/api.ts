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
  const headers = new Headers(init.headers)
  headers.set('Accept', 'application/json')
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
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
  return (res.status === 204 ? undefined : await res.json()) as T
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
