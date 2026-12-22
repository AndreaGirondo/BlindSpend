import { useState, type FormEvent } from 'react'
import { api, type CurrentUser } from '../api/client'
import { Brand } from './Brand'

type Props = {
  onSignedIn: (user: CurrentUser) => void
}

const minPasswordLength = 12
const unreachable = 'The server cannot be reached. Try again in a moment.'

export function SignIn({ onSignedIn }: Props) {
  const [creating, setCreating] = useState(false)
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [errors, setErrors] = useState<string[]>([])
  const [sending, setSending] = useState(false)

  async function send(): Promise<string[]> {
    const body = { email: email.trim(), password }
    try {
      const { data, error, response } = creating
        ? await api.POST('/api/auth/register', { body })
        : await api.POST('/api/auth/login', { body })

      if (data) {
        onSignedIn(data)
        return []
      }
      if (response.status === 401) {
        return ['Wrong email or password, or too many attempts. Wait a few minutes before trying again.']
      }
      const messages = error && 'errors' in error ? Object.values(error.errors ?? {}).flat() : []
      return messages.length > 0 ? messages : [unreachable]
    } catch {
      return [unreachable]
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSending(true)
    setErrors([])
    setErrors(await send())
    setSending(false)
  }

  return (
    <main className="sign-in">
      <Brand />
      <form className="panel" onSubmit={submit}>
        <h2>{creating ? 'Create your account' : 'Sign in'}</h2>

        <label>
          Email
          <input
            type="email"
            autoComplete="username"
            required
            maxLength={256}
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
        </label>

        <label>
          Password
          <input
            type="password"
            autoComplete={creating ? 'new-password' : 'current-password'}
            required
            minLength={creating ? minPasswordLength : undefined}
            maxLength={128}
            aria-describedby={creating ? 'password-hint' : undefined}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </label>
        {creating && (
          <p id="password-hint" className="muted small">
            At least {minPasswordLength} characters. A short sentence works well.
          </p>
        )}

        {errors.length > 0 && (
          <div className="error" role="alert">
            {errors.map((message) => (
              <p key={message} className="small">
                {message}
              </p>
            ))}
          </div>
        )}

        <button type="submit" disabled={sending}>
          {creating ? 'Create account' : 'Sign in'}
        </button>
        <button
          type="button"
          className="ghost"
          onClick={() => {
            setCreating(!creating)
            setErrors([])
          }}
        >
          {creating ? 'I already have an account' : 'Create an account'}
        </button>
      </form>
    </main>
  )
}
