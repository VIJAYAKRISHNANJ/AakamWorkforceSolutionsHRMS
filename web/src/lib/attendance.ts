// Shared attendance helpers: status labels and colours, time formatting and the device location
import type { DayStatus, Location } from './api'

export const STATUS: Record<DayStatus, { label: string; cell: string; badge: 'green' | 'red' | 'amber' | 'slate' | 'brand' }> = {
  Present: { label: 'Present', cell: 'bg-emerald-50 text-emerald-700', badge: 'green' },
  HalfDay: { label: 'Half day', cell: 'bg-orange-50 text-orange-700', badge: 'amber' },
  Absent: { label: 'Absent', cell: 'bg-red-50 text-red-700', badge: 'red' },
  MissedPunch: { label: 'Missed check-out', cell: 'bg-amber-50 text-amber-800', badge: 'amber' },
  InProgress: { label: 'Checked in', cell: 'bg-brand-50 text-brand-700', badge: 'brand' },
  NotCheckedIn: { label: 'Not checked in', cell: 'bg-white text-slate-500', badge: 'slate' },
  Holiday: { label: 'Holiday', cell: 'bg-slate-100 text-slate-600', badge: 'slate' },
  WeeklyOff: { label: 'Weekly off', cell: 'bg-slate-100 text-slate-500', badge: 'slate' },
  Upcoming: { label: '', cell: 'bg-white text-slate-400', badge: 'slate' },
  NotEmployed: { label: 'Not employed', cell: 'bg-white text-slate-300', badge: 'slate' },
  Leave: { label: 'On leave', cell: 'bg-sky-50 text-sky-700', badge: 'brand' },
  UnpaidLeave: { label: 'Unpaid leave', cell: 'bg-red-50 text-red-700', badge: 'red' },
  HalfDayLeave: { label: 'Half-day leave', cell: 'bg-sky-50 text-sky-700', badge: 'brand' },
}

/** Register cell code → colour classes */
export const CODE_CELL: Record<string, string> = {
  P: 'text-emerald-700',
  HD: 'bg-orange-50 text-orange-700',
  A: 'bg-red-50 text-red-700',
  MP: 'bg-amber-50 text-amber-800',
  IN: 'bg-brand-50 text-brand-700',
  H: 'bg-slate-100 text-slate-500',
  WO: 'bg-slate-100 text-slate-400',
  '-': 'text-slate-300',
  LOP: 'bg-red-50 text-red-700',
  '½LOP': 'bg-red-50 text-red-700',
}

/** Leave codes (CL, SL, ½CL …) are not fixed, so anything not listed above is shown as leave */
export const codeCell = (code: string) => CODE_CELL[code] ?? (code ? 'bg-sky-50 text-sky-700' : 'text-slate-300')

/** "09:42:00" → "09:42" */
export const hhmm = (t: string | null | undefined) => (t ? t.slice(0, 5) : '—')

/** 485 → "8h 05m" */
export function hours(minutes: number) {
  if (!minutes) return '0h'
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return m ? `${h}h ${String(m).padStart(2, '0')}m` : `${h}h`
}

export const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']

/** Year and month after adding delta months */
export function shiftMonth(year: number, month: number, delta: number) {
  const d = new Date(year, month - 1 + delta, 1)
  return { year: d.getFullYear(), month: d.getMonth() + 1 }
}

const LOCATION_KEY = 'aakam.attendance.location'
export const locationPreference = {
  get: () => localStorage.getItem(LOCATION_KEY) === 'on',
  set: (on: boolean) => localStorage.setItem(LOCATION_KEY, on ? 'on' : 'off'),
}

/** The device's location, or null if the person declines or it takes too long. Never blocks a punch. */
export function currentLocation(timeoutMs = 8000): Promise<Location | null> {
  if (!('geolocation' in navigator)) return Promise.resolve(null)
  return new Promise((resolve) => {
    navigator.geolocation.getCurrentPosition(
      (p) => resolve({ latitude: p.coords.latitude, longitude: p.coords.longitude, accuracyMeters: Math.round(p.coords.accuracy) }),
      () => resolve(null),
      { enableHighAccuracy: true, timeout: timeoutMs, maximumAge: 60_000 },
    )
  })
}
