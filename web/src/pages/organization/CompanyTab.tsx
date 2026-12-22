import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Building2, Check, ImageUp, Loader2, Trash2 } from 'lucide-react'
import { orgApi, type CompanyProfile, type CompanyUpdate } from '../../lib/api'
import { useAuth } from '../../auth/AuthContext'
import { ErrorBanner } from '../../components/ui'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatDateTime } from '../../lib/format'

const MAX_LOGO_BYTES = 300 * 1024
const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December']

type Field = keyof Omit<CompanyUpdate, 'financialYearStartMonth'>

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="border-line rounded-xl border bg-white p-5">
      <h3 className="mb-4 font-semibold">{title}</h3>
      <div className="grid gap-4 sm:grid-cols-2">{children}</div>
    </section>
  )
}

export function CompanyTab() {
  const { user } = useAuth()
  const canManage = user?.permissions.includes('company.manage') ?? false
  const [company, setCompany] = useState<CompanyProfile | null>(null)
  const [form, setForm] = useState<CompanyUpdate | null>(null)
  const [busy, setBusy] = useState(false)
  const [logoBusy, setLogoBusy] = useState(false)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const fileRef = useRef<HTMLInputElement>(null)

  function apply(c: CompanyProfile) {
    setCompany(c)
    const { logoDataUrl: _logo, updatedAtUtc: _updated, ...rest } = c
    setForm(rest)
  }

  useEffect(() => {
    orgApi
      .getCompany()
      .then(apply)
      .catch((err) => setError(err instanceof Error ? err.message : 'Could not load company details.'))
  }, [])

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (!form) return
    setBusy(true)
    setError(null)
    setSaved(false)
    try {
      apply(await orgApi.updateCompany(form))
      setSaved(true)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not save.')
    } finally {
      setBusy(false)
    }
  }

  async function setLogo(dataUrl: string | null) {
    setLogoBusy(true)
    setError(null)
    try {
      const c = await orgApi.setLogo(dataUrl)
      setCompany((prev) => (prev ? { ...prev, logoDataUrl: c.logoDataUrl, updatedAtUtc: c.updatedAtUtc } : c))
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Could not update the logo.')
    } finally {
      setLogoBusy(false)
    }
  }

  function pickLogo(file: File | undefined) {
    if (!file) return
    if (!['image/png', 'image/jpeg', 'image/webp'].includes(file.type)) return setError('The logo must be a PNG, JPEG or WebP image.')
    if (file.size > MAX_LOGO_BYTES) return setError('The logo must be 300 KB or smaller.')
    const reader = new FileReader()
    reader.onload = () => setLogo(reader.result as string)
    reader.readAsDataURL(file)
  }

  if (!form || !company)
    return (
      <>
        <ErrorBanner message={error} />
        {!error && (
          <div className="text-muted flex items-center gap-2 p-6 text-sm">
            <Loader2 className="size-4 animate-spin" /> Loading company details…
          </div>
        )}
      </>
    )

  const field = (key: Field, label: string, opts: { placeholder?: string; wide?: boolean; upper?: boolean; type?: string; max?: number } = {}) => (
    <div className={opts.wide ? 'sm:col-span-2' : ''}>
      <label className="mb-1.5 block text-sm font-medium" htmlFor={`c-${key}`}>
        {label}
      </label>
      <input
        id={`c-${key}`}
        type={opts.type ?? 'text'}
        className={inputClass + (opts.upper ? ' uppercase' : '') + (canManage ? '' : ' bg-slate-50')}
        value={form[key] ?? ''}
        onChange={(e) => setForm({ ...form, [key]: e.target.value })}
        placeholder={canManage ? opts.placeholder : undefined}
        maxLength={opts.max}
        readOnly={!canManage}
        required={key === 'legalName'}
      />
    </div>
  )

  return (
    <form onSubmit={submit} className="space-y-5">
      <ErrorBanner message={error} />

      <section className="border-line flex flex-col gap-4 rounded-xl border bg-white p-5 sm:flex-row sm:items-center">
        <div className="border-line flex size-24 shrink-0 items-center justify-center overflow-hidden rounded-xl border bg-slate-50">
          {company.logoDataUrl ? (
            <img src={company.logoDataUrl} alt="Company logo" className="size-full object-contain" />
          ) : (
            <Building2 className="size-10 text-slate-300" />
          )}
        </div>
        <div className="flex-1">
          <h3 className="font-semibold">Logo</h3>
          <p className="text-muted text-sm">Shown on payslips and letters. PNG, JPEG or WebP, up to 300 KB.</p>
          {canManage && (
            <div className="mt-3 flex flex-wrap gap-2">
              <input ref={fileRef} type="file" accept="image/png,image/jpeg,image/webp" className="hidden" onChange={(e) => pickLogo(e.target.files?.[0])} />
              <button type="button" className={secondaryButton} onClick={() => fileRef.current?.click()} disabled={logoBusy}>
                {logoBusy ? <Loader2 className="size-4 animate-spin" /> : <ImageUp className="size-4" />}
                {company.logoDataUrl ? 'Change logo' : 'Upload logo'}
              </button>
              {company.logoDataUrl && (
                <button type="button" className={secondaryButton} onClick={() => setLogo(null)} disabled={logoBusy}>
                  <Trash2 className="size-4" /> Remove
                </button>
              )}
            </div>
          )}
        </div>
      </section>

      <Section title="Company">
        {field('legalName', 'Legal name', { placeholder: 'Aakam Workforce Solution Pvt Ltd', max: 200 })}
        {field('displayName', 'Short name (optional)', { placeholder: 'Aakam', max: 100 })}
      </Section>

      <Section title="Address">
        {field('addressLine1', 'Address line 1', { wide: true, max: 200 })}
        {field('addressLine2', 'Address line 2', { wide: true, max: 200 })}
        {field('city', 'City', { max: 100 })}
        {field('state', 'State', { placeholder: 'Karnataka', max: 100 })}
        {field('pincode', 'PIN code', { placeholder: '560001', max: 10 })}
        {field('country', 'Country', { max: 100 })}
      </Section>

      <Section title="Contact">
        {field('phone', 'Phone', { type: 'tel', max: 30 })}
        {field('email', 'Email', { type: 'email', placeholder: 'hr@company.com', max: 256 })}
        {field('website', 'Website', { wide: true, placeholder: 'https://', max: 200 })}
      </Section>

      <Section title="Statutory numbers">
        {field('pan', 'PAN', { upper: true, placeholder: 'ABCDE1234F', max: 10 })}
        {field('tan', 'TAN', { upper: true, placeholder: 'BLRA12345B', max: 10 })}
        {field('gstin', 'GSTIN', { upper: true, placeholder: '29ABCDE1234F1Z5', max: 15 })}
        {field('pfRegistrationNo', 'PF registration number', { upper: true, max: 30 })}
        {field('esiRegistrationNo', 'ESI registration number', { upper: true, max: 30 })}
        <div>
          <label className="mb-1.5 block text-sm font-medium" htmlFor="c-fy">
            Financial year starts in
          </label>
          <select
            id="c-fy"
            className={inputClass + (canManage ? '' : ' bg-slate-50')}
            value={form.financialYearStartMonth}
            onChange={(e) => setForm({ ...form, financialYearStartMonth: Number(e.target.value) })}
            disabled={!canManage}
          >
            {MONTHS.map((m, i) => (
              <option key={m} value={i + 1}>
                {m}
              </option>
            ))}
          </select>
        </div>
      </Section>

      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="text-muted text-xs">{company.updatedAtUtc ? `Last updated ${formatDateTime(company.updatedAtUtc)}` : 'Not saved yet'}</p>
        {canManage && (
          <div className="flex items-center gap-3">
            {saved && (
              <span className="flex items-center gap-1 text-sm text-emerald-700">
                <Check className="size-4" /> Saved
              </span>
            )}
            <button className={primaryButton} disabled={busy}>
              {busy && <Loader2 className="size-4 animate-spin" />}
              Save company details
            </button>
          </div>
        )}
      </div>
    </form>
  )
}
