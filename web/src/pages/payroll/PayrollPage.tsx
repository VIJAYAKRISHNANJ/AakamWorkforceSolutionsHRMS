import { useEffect, useState, type FormEvent } from 'react'
import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { Check, IndianRupee, Loader2, Settings2, Users } from 'lucide-react'
import { payrollApi, type PayrollSettings } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { ErrorBanner } from '../../components/ui'
import { inputClass, primaryButton } from '../../components/styles'
import { RunDetailPage, RunsTab } from './RunsTab'
import { SalariesTab } from './SalariesTab'

/** PF, ESI and professional tax rates. */
function SettingsTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('payroll.manage') ?? false
  const [form, setForm] = useState<PayrollSettings | null>(null)
  const [busy, setBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    payrollApi
      .settings()
      .then(setForm)
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load the rates.'))
  }, [])

  if (!form)
    return error ? (
      <ErrorBanner message={error} />
    ) : (
      <div className="text-muted flex items-center gap-2 text-sm">
        <Loader2 className="size-4 animate-spin" /> Loading…
      </div>
    )

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    setSaved(false)
    try {
      setForm(await payrollApi.saveSettings(form!))
      setSaved(true)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  const num = (key: Exclude<keyof PayrollSettings, 'pfOnFullBasic' | 'professionalTaxSlabs'>, label: string, step = '0.01') => (
    <div>
      <label className="mb-1.5 block text-sm font-medium" htmlFor={`p-${key}`}>
        {label}
      </label>
      <input
        id={`p-${key}`}
        type="number"
        step={step}
        min={0}
        className={inputClass}
        value={form[key]}
        disabled={!canManage}
        onChange={(e) => setForm({ ...form, [key]: Number(e.target.value) })}
      />
    </div>
  )

  return (
    <form onSubmit={submit} className="max-w-3xl space-y-5">
      <ErrorBanner message={error} />
      <section className="border-line grid gap-4 rounded-xl border bg-white p-5 sm:grid-cols-3">
        <h3 className="font-semibold sm:col-span-3">Provident fund</h3>
        {num('pfEmployeeRate', 'Employee %')}
        {num('pfEmployerRate', 'Employer %')}
        {num('pfWageCeiling', 'Wage ceiling (₹)', '1')}
        <label className="flex items-center gap-2 text-sm sm:col-span-3">
          <input
            type="checkbox"
            className="accent-brand-500"
            checked={form.pfOnFullBasic}
            disabled={!canManage}
            onChange={(e) => setForm({ ...form, pfOnFullBasic: e.target.checked })}
          />
          Work out PF on the full basic (not capped at the ceiling)
        </label>
      </section>
      <section className="border-line grid gap-4 rounded-xl border bg-white p-5 sm:grid-cols-3">
        <h3 className="font-semibold sm:col-span-3">ESI</h3>
        {num('esiEmployeeRate', 'Employee %')}
        {num('esiEmployerRate', 'Employer %')}
        {num('esiWageLimit', 'Applies up to gross (₹)', '1')}
      </section>
      <section className="border-line rounded-xl border bg-white p-5">
        <h3 className="mb-3 font-semibold">Professional tax</h3>
        <label className="mb-1.5 block text-sm font-medium" htmlFor="p-pt">
          Slabs on monthly gross
        </label>
        <input
          id="p-pt"
          className={inputClass + ' font-mono'}
          value={form.professionalTaxSlabs}
          disabled={!canManage}
          onChange={(e) => setForm({ ...form, professionalTaxSlabs: e.target.value })}
        />
        <p className="text-muted mt-1 text-xs">
          Each slab is "from:amount". "0:0,25000:200" means nothing below ₹25,000 and ₹200 from ₹25,000 (Karnataka). Check your state's rules.
        </p>
      </section>
      {canManage && (
        <div className="flex items-center justify-end gap-3">
          {saved && (
            <span className="flex items-center gap-1 text-sm text-emerald-700">
              <Check className="size-4" /> Saved
            </span>
          )}
          <button className={primaryButton} disabled={busy}>
            {busy && <Loader2 className="size-4 animate-spin" />}
            Save rates
          </button>
        </div>
      )}
    </form>
  )
}

const TABS = [
  { path: 'runs', label: 'Payroll runs', icon: IndianRupee, element: <RunsTab /> },
  { path: 'salaries', label: 'Salaries', icon: Users, element: <SalariesTab /> },
  { path: 'settings', label: 'PF, ESI & PT', icon: Settings2, element: <SettingsTab /> },
]

export function PayrollPage() {
  return (
    <Routes>
      <Route path="runs/:id" element={<RunDetailPage />} />
      <Route
        path="*"
        element={
          <div className="mx-auto max-w-7xl p-4 lg:p-8">
            <div className="mb-6">
              <p className="text-muted text-xs font-semibold tracking-[0.25em] uppercase">Payroll</p>
              <h2 className="mt-1 text-2xl font-bold">Payroll</h2>
            </div>
            <nav className="border-line mb-6 flex gap-1 overflow-x-auto border-b" aria-label="Payroll sections">
              {TABS.map((t) => (
                <NavLink
                  key={t.path}
                  to={`/payroll/${t.path}`}
                  className={({ isActive }) =>
                    'flex shrink-0 items-center gap-2 border-b-2 px-3 py-2.5 text-sm font-medium transition ' +
                    (isActive ? 'border-brand-500 text-brand-600' : 'text-muted hover:text-ink border-transparent')
                  }
                >
                  <t.icon className="size-4" />
                  {t.label}
                </NavLink>
              ))}
            </nav>
            <Routes>
              {TABS.map((t) => (
                <Route key={t.path} path={t.path} element={t.element} />
              ))}
              <Route path="*" element={<Navigate to="runs" replace />} />
            </Routes>
          </div>
        }
      />
    </Routes>
  )
}
