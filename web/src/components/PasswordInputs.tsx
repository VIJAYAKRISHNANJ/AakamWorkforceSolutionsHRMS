import { useState } from 'react'
import { Check, Eye, EyeOff, Lock, X } from 'lucide-react'
import { PASSWORD_RULES } from '../lib/passwordRules'

export function PasswordField(props: {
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

/** Live checklist that turns green as the password meets each rule */
export function PasswordRuleList({ password }: { password: string }) {
  return (
    <ul className="grid gap-1.5 text-sm sm:grid-cols-2" aria-label="Password rules">
      {PASSWORD_RULES.map((r) => {
        const ok = r.test(password)
        return (
          <li key={r.label} className={'flex items-center gap-2 ' + (ok ? 'text-emerald-700' : 'text-muted')}>
            {ok ? <Check className="size-4" /> : <X className="size-4" />}
            {r.label}
          </li>
        )
      })}
    </ul>
  )
}
