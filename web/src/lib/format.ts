// Display helpers: dates, role and audit labels

export function formatDateTime(iso: string | null | undefined) {
  if (!iso) return '—'
  return new Date(iso).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })
}

export const ROLE_LABELS: Record<string, string> = {
  SuperAdmin: 'Super Administrator',
  CompanyAdmin: 'Company Administrator',
  HRAdmin: 'HR Administrator',
  Recruiter: 'Recruiter',
  PayrollAdmin: 'Payroll Administrator',
  Manager: 'Manager',
  Employee: 'Employee',
  ClientUser: 'Client User',
}

export const roleLabel = (r: string) => ROLE_LABELS[r] ?? r

const ACTION_LABELS: Record<string, string> = {
  'login.success': 'Signed in',
  'login.failure': 'Sign-in failed',
  logout: 'Signed out',
  'password.change': 'Changed password',
  'user.create': 'Created user',
  'user.update': 'Updated user',
  'user.unlock': 'Unlocked user',
  'user.reset_password': 'Reset user password',
  'role.permissions': 'Changed role permissions',
}

export const actionLabel = (a: string) => ACTION_LABELS[a] ?? a

const FAILURE_LABELS: Record<string, string> = {
  bad_password: 'Wrong password',
  unknown_user: 'Unknown username',
  locked_out: 'Account locked',
  inactive: 'Account inactive',
}

export const failureLabel = (r: string | null) => (r ? (FAILURE_LABELS[r] ?? r) : '')

/** Short device description from a browser user-agent string */
export function deviceLabel(ua: string | null) {
  if (!ua) return '—'
  const os = /Android/i.test(ua) ? 'Android' : /iPhone|iPad/i.test(ua) ? 'iOS' : /Windows/i.test(ua) ? 'Windows' : /Mac OS/i.test(ua) ? 'macOS' : /Linux/i.test(ua) ? 'Linux' : ''
  const app = /curl/i.test(ua) ? 'curl' : /Edg\//.test(ua) ? 'Edge' : /Chrome\//.test(ua) ? 'Chrome' : /Firefox\//.test(ua) ? 'Firefox' : /Safari\//.test(ua) ? 'Safari' : 'Other'
  return [app, os].filter(Boolean).join(' · ')
}

/** "just now", "5 min ago", "3 h ago", then the date */
export function timeAgo(iso: string) {
  const seconds = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000)
  if (seconds < 60) return 'just now'
  if (seconds < 3600) return `${Math.floor(seconds / 60)} min ago`
  if (seconds < 86400) return `${Math.floor(seconds / 3600)} h ago`
  return formatDateTime(iso)
}
