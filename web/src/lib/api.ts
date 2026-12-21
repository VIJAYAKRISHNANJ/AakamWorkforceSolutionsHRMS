// Thin wrapper around fetch for the Aakam HRMS API (/api/v1).
import { mockLogin } from './mockApi'

const API_BASE = (import.meta.env.VITE_API_URL ?? '') + '/api/v1'
const USE_MOCK = import.meta.env.VITE_USE_MOCK_API === 'true'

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
  tenantName: string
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
    let message = `Request failed (${res.status})`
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
    USE_MOCK
      ? mockLogin(username, password)
      : apiFetch<LoginResponse>('/auth/login', {
          method: 'POST',
          body: JSON.stringify({ username, password }),
        }),
}
