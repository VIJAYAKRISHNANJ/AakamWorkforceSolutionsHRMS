import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { KeyRound, Loader2 } from 'lucide-react'
import { Brand } from '../components/Brand'
import { useAuth } from '../auth/AuthContext'
import { meetsPasswordRules } from '../lib/passwordRules'
import { PasswordField, PasswordRuleList } from '../components/PasswordInputs'


export function ChangePasswordPage() {
  const { user, changePassword, logout } = useAuth()
  const navigate = useNavigate()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const forced = user?.mustChangePassword ?? false
  const allRulesPass = meetsPasswordRules(next)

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
            <PasswordRuleList password={next} />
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
