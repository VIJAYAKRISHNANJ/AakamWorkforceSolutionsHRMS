import { useState, type FormEvent, type ReactNode } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { CheckCircle2, KeyRound, Loader2, Mail } from 'lucide-react'
import { Brand } from '../components/Brand'
import { PasswordField, PasswordRuleList } from '../components/PasswordInputs'
import { authApi } from '../lib/api'
import { meetsPasswordRules } from '../lib/passwordRules'

/** Centered card used by the public password pages */
function AuthCard(props: { icon: ReactNode; title: string; subtitle: string; children: ReactNode }) {
  return (
    <div className="bg-surface flex min-h-full items-center justify-center px-6 py-10">
      <div className="w-full max-w-md">
        <Brand />
        <div className="border-line mt-8 rounded-2xl border bg-white p-6 shadow-sm sm:p-8">
          <div className="bg-brand-50 text-brand-600 grid size-12 place-items-center rounded-xl">{props.icon}</div>
          <h2 className="mt-4 text-2xl font-bold">{props.title}</h2>
          <p className="text-muted mt-2 text-sm">{props.subtitle}</p>
          {props.children}
        </div>
        <p className="mt-6 text-center text-sm">
          <Link to="/login" className="text-brand-600 font-medium hover:underline">
            Back to sign in
          </Link>
        </p>
      </div>
    </div>
  )
}

const errorBox = 'mt-6 rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm font-medium text-red-700'
const submitButton =
  'bg-button-gradient flex w-full items-center justify-center gap-2 rounded-lg py-3 font-medium text-white shadow-sm transition hover:opacity-95 disabled:opacity-70'

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('')
  const [sent, setSent] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    if (!email.includes('@')) return setError('Enter the email address you sign in with.')
    setBusy(true)
    try {
      setSent((await authApi.forgotPassword(email.trim())).message)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Something went wrong. Try again.')
    } finally {
      setBusy(false)
    }
  }

  if (sent)
    return (
      <AuthCard icon={<Mail className="size-6" />} title="Check your email" subtitle={sent}>
        <p className="text-muted mt-4 text-sm">
          Not there? Check spam, or ask your administrator to reset your password from Users &amp; Roles.
        </p>
      </AuthCard>
    )

  return (
    <AuthCard
      icon={<KeyRound className="size-6" />}
      title="Forgot your password?"
      subtitle="Enter your email and we will send you a link to choose a new one."
    >
      {error && (
        <div role="alert" className={errorBox}>
          {error}
        </div>
      )}
      <form onSubmit={onSubmit} className="mt-6 space-y-5" noValidate>
        <div>
          <label htmlFor="fp-email" className="mb-2 block text-sm font-medium">
            Email
          </label>
          <div className="relative">
            <Mail className="text-muted pointer-events-none absolute top-1/2 left-4 size-5 -translate-y-1/2" />
            <input
              id="fp-email"
              type="email"
              autoComplete="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              placeholder="you@company.com"
              className="border-line focus:border-brand-500 focus:ring-brand-100 w-full rounded-lg border bg-white py-3 pr-4 pl-12 outline-none focus:ring-4"
            />
          </div>
        </div>
        <button type="submit" disabled={busy} className={submitButton}>
          {busy && <Loader2 className="size-5 animate-spin" />}
          {busy ? 'Sending…' : 'Send reset link'}
        </button>
      </form>
    </AuthCard>
  )
}

export function ResetPasswordPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const email = params.get('email') ?? ''
  const token = params.get('token') ?? ''
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [done, setDone] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  if (!email || !token)
    return (
      <AuthCard
        icon={<KeyRound className="size-6" />}
        title="Link not complete"
        subtitle="This reset link is missing some parts. Open it again from the email, or ask for a new one."
      >
        <Link to="/forgot-password" className={submitButton + ' mt-6'}>
          Ask for a new link
        </Link>
      </AuthCard>
    )

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    if (!meetsPasswordRules(next)) return setError('The new password does not meet all the rules below.')
    if (next !== confirm) return setError('The new passwords do not match.')
    setBusy(true)
    try {
      setDone((await authApi.resetPassword(email, token, next)).message)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Password could not be changed.')
    } finally {
      setBusy(false)
    }
  }

  if (done)
    return (
      <AuthCard icon={<CheckCircle2 className="size-6" />} title="Password changed" subtitle={done}>
        <button className={submitButton + ' mt-6'} onClick={() => navigate('/login', { replace: true })}>
          Sign in
        </button>
      </AuthCard>
    )

  return (
    <AuthCard icon={<KeyRound className="size-6" />} title="Choose a new password" subtitle={`For ${email}`}>
      {error && (
        <div role="alert" className={errorBox}>
          {error}
          {error.includes('expired') && (
            <>
              {' '}
              <Link to="/forgot-password" className="underline">
                Ask for a new link
              </Link>
            </>
          )}
        </div>
      )}
      <form onSubmit={onSubmit} className="mt-6 space-y-5" noValidate>
        <PasswordField id="rp-new" label="New password" value={next} onChange={setNext} autoComplete="new-password" />
        <PasswordRuleList password={next} />
        <PasswordField id="rp-confirm" label="Confirm new password" value={confirm} onChange={setConfirm} autoComplete="new-password" />
        <button type="submit" disabled={busy} className={submitButton}>
          {busy && <Loader2 className="size-5 animate-spin" />}
          {busy ? 'Saving…' : 'Save new password'}
        </button>
      </form>
    </AuthCard>
  )
}
