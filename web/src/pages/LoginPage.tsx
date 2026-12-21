import { useState, type FormEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate } from 'react-router-dom'
import { Eye, EyeOff, Loader2, Lock, LogIn, User } from 'lucide-react'
import { Brand } from '../components/Brand'
import { useAuth } from '../auth/AuthContext'

export function LoginPage() {
  const { user, login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  const from = (location.state as { from?: string } | null)?.from ?? '/'
  if (user) return <Navigate to={user.mustChangePassword ? '/change-password' : from} replace />

  async function onSubmit(e: FormEvent) {
    e.preventDefault()
    setError(null)
    if (!username.trim() || !password) {
      setError('Enter your username or email and password.')
      return
    }
    setBusy(true)
    try {
      const signedIn = await login(username.trim(), password)
      navigate(signedIn.mustChangePassword ? '/change-password' : from, { replace: true })
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign in failed.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="flex min-h-full flex-col lg:flex-row">
      {/* Brand panel: full height on laptop/desktop, a header band on phones */}
      <aside className="bg-brand-gradient relative flex flex-col px-6 py-6 text-white lg:w-[52%] lg:px-12 lg:py-12">
        <Brand tone="light" />
        <div className="hidden flex-1 flex-col justify-center lg:flex">
          <p className="text-sm font-semibold tracking-[0.25em] text-white/90">ENTERPRISE HR PLATFORM</p>
          <h1 className="mt-6 max-w-xl text-5xl leading-tight font-bold xl:text-6xl">
            Manage your workforce with confidence.
          </h1>
          <p className="mt-8 max-w-lg text-lg leading-relaxed text-white/90">
            A unified HR platform for workforce management, recruitment, onboarding, payroll, performance,
            training and organizational operations.
          </p>
        </div>
        <p className="hidden text-sm text-white/90 lg:block">Aakam HRMS</p>
      </aside>

      {/* Sign-in form */}
      <main className="bg-surface flex flex-1 items-center justify-center px-6 py-10">
        <div className="w-full max-w-md">
          <h2 className="text-3xl font-bold">Welcome back</h2>
          <p className="text-muted mt-2 text-sm">Sign in to access your Aakam HRMS workspace.</p>

          {error && (
            <div
              role="alert"
              className="mt-8 rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm font-medium text-red-700"
            >
              {error}
            </div>
          )}

          <form onSubmit={onSubmit} className="mt-8 space-y-5" noValidate>
            <div>
              <label htmlFor="username" className="mb-2 block text-sm font-medium">
                Username or Email
              </label>
              <div className="relative">
                <User className="text-muted pointer-events-none absolute top-1/2 left-4 size-5 -translate-y-1/2" />
                <input
                  id="username"
                  autoComplete="username"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder="Enter username or email"
                  className="border-line focus:border-brand-500 focus:ring-brand-100 w-full rounded-lg border bg-white py-3 pr-4 pl-12 outline-none focus:ring-4"
                />
              </div>
            </div>

            <div>
              <div className="mb-2 flex items-center justify-between">
                <label htmlFor="password" className="block text-sm font-medium">
                  Password
                </label>
                <Link to="/forgot-password" className="text-brand-600 text-sm font-medium hover:underline">
                  Forgot password?
                </Link>
              </div>
              <div className="relative">
                <Lock className="text-muted pointer-events-none absolute top-1/2 left-4 size-5 -translate-y-1/2" />
                <input
                  id="password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="Enter your password"
                  className="border-line focus:border-brand-500 focus:ring-brand-100 w-full rounded-lg border bg-white py-3 pr-12 pl-12 outline-none focus:ring-4"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword((s) => !s)}
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                  className="text-muted hover:text-ink absolute top-1/2 right-3 -translate-y-1/2 rounded p-1"
                >
                  {showPassword ? <EyeOff className="size-5" /> : <Eye className="size-5" />}
                </button>
              </div>
            </div>

            <button
              type="submit"
              disabled={busy}
              className="bg-button-gradient flex w-full items-center justify-center gap-2 rounded-lg py-3 font-medium text-white shadow-sm transition hover:opacity-95 disabled:opacity-70"
            >
              {busy ? <Loader2 className="size-5 animate-spin" /> : <LogIn className="size-5" />}
              {busy ? 'Signing in…' : 'Sign in'}
            </button>
          </form>

          <p className="text-muted mt-10 text-center text-xs leading-relaxed">
            Authorized users only. Your access is controlled by your assigned system role and permissions.
          </p>
        </div>
      </main>
    </div>
  )
}
