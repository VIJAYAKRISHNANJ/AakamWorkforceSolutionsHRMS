import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { Check, Eye, EyeOff, KeyRound, Loader2, Lock, X } from 'lucide-react'
import { Brand } from '../components/Brand'
import { useAuth } from '../auth/AuthContext'

// Mirrors the API's password policy (FR-AUTH-002)
const RULES: { label: string; test: (p: string) => boolean }[] = [
  { label: 'At least 8 characters', test: (p) => p.length >= 8 },
  { label: 'An uppercase letter (A–Z)', test: (p) => /[A-Z]/.test(p) },
  { label: 'A lowercase letter (a–z)', test: (p) => /[a-z]/.test(p) },
  { label: 'A number (0–9)', test: (p) => /\d/.test(p) },
  { label: 'A symbol (e.g. ! @ # $)', test: (p) => /[^A-Za-z0-9]/.test(p) },
]

function PasswordField(props: {
  id: string
  label: string
  value: string
  onChange: (v: string) => void
  autoComplete: string
}) {
  const [show, setShow] = useState(false)
  return (
    <div>
      <label htmlFor={props.id} className="mb-2 block text-sm font-medium">
        {props.label}
      </label>
      <div className="relative">
        <Lock className="text-muted pointer-events-none absolute top-1/2 left-4 size-5 -translate-y-1/2" />
        <input
          id={props.id}
          type={show ? 'text' : 'password'}
          autoComplete={props.autoComplete}
          value={props.value}
          onChange={(e) => props.onChange(e.target.value)}
          className="border-line focus:border-brand-500 focus:ring-brand-100 w-full rounded-lg border bg-white py-3 pr-12 pl-12 outline-none focus:ring-4"
        />
        <button
          type="button"
          onClick={() => setShow((s) => !s)}
          aria-label={show ? 'Hide password' : 'Show password'}
          className="text-muted hover:text-ink absolute top-1/2 right-3 -translate-y-1/2 rounded p-1"
        >
          {show ? <EyeOff className="size-5" /> : <Eye className="size-5" />}
        </button>
      </div>
    </div>
  )
}

export function ChangePasswordPage() {
  const { user, changePassword, logout } = useAuth()
  const navigate = useNavigate()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const forced = user?.mustChangePassword ?? false
  const allRulesPass = RULES.every((r) => r.test(next))

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    if (!current || !next) return setError('Fill in all the fields.')
    if (!allRulesPass) return setError('The new password does not meet all the rules below.')
    if (next !== confirm) return setError('The new passwords do not match.')
    setBusy(true)
    try {
      await changePassword(current, next)
      navigate('/', { replace: true })
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Password could not be changed.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="bg-surface flex min-h-full items-center justify-center px-6 py-10">
      <div className="w-full max-w-md">
        <Brand />
        <div className="border-line mt-8 rounded-2xl border bg-white p-6 shadow-sm sm:p-8">
          <div className="bg-brand-50 text-brand-600 grid size-12 place-items-center rounded-xl">
            <KeyRound className="size-6" />
          </div>
          <h2 className="mt-4 text-2xl font-bold">{forced ? 'Set your own password' : 'Change password'}</h2>
          <p className="text-muted mt-2 text-sm">
            {forced
              ? 'For your security, replace the starting password you were given before you continue.'
              : 'Choose a strong password you do not use anywhere else.'}
          </p>

          {error && (
            <div role="alert" className="mt-6 rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm font-medium text-red-700">
              {error}
            </div>
          )}

          <form onSubmit={onSubmit} className="mt-6 space-y-5" noValidate>
            <PasswordField id="current" label="Current password" value={current} onChange={setCurrent} autoComplete="current-password" />
            <PasswordField id="new" label="New password" value={next} onChange={setNext} autoComplete="new-password" />
            <ul className="grid gap-1.5 text-sm sm:grid-cols-2" aria-label="Password rules">
              {RULES.map((r) => {
                const ok = r.test(next)
                return (
                  <li key={r.label} className={'flex items-center gap-2 ' + (ok ? 'text-emerald-700' : 'text-muted')}>
                    {ok ? <Check className="size-4" /> : <X className="size-4" />}
                    {r.label}
                  </li>
                )
              })}
            </ul>
            <PasswordField id="confirm" label="Confirm new password" value={confirm} onChange={setConfirm} autoComplete="new-password" />

            <button
              type="submit"
              disabled={busy}
              className="bg-button-gradient flex w-full items-center justify-center gap-2 rounded-lg py-3 font-medium text-white shadow-sm transition hover:opacity-95 disabled:opacity-70"
            >
              {busy && <Loader2 className="size-5 animate-spin" />}
              {busy ? 'Saving…' : 'Save new password'}
            </button>
          </form>

          <div className="mt-6 text-center text-sm">
            {forced ? (
              <button onClick={logout} className="text-muted hover:text-ink">
                Sign out instead
              </button>
            ) : (
              <Link to="/" className="text-brand-600 font-medium hover:underline">
                Back to dashboard
              </Link>
            )}
          </div>
        </div>
      </div>
    </div>
  )
}
