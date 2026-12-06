import { useState } from 'react'
import type { FormEvent } from 'react'
import { Button, Card, Input, Spinner } from '@fluentui/react-components'
import { BuildingRegular } from '@fluentui/react-icons'

type LoginProps = {
  onSignIn: (userName: string, password: string) => Promise<void>
  error: string
}

export function Login({ onSignIn, error }: LoginProps) {
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [busy, setBusy] = useState(false)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    const errors: Record<string, string> = {}
    if (!userName.trim()) errors.userName = 'Username is required.'
    if (!password) errors.password = 'Password is required.'
    setFieldErrors(errors)
    if (Object.keys(errors).length > 0) return
    setBusy(true)
    await onSignIn(userName.trim(), password)
    setBusy(false)
  }

  const updateField = (field: 'userName' | 'password', value: string) => {
    if (field === 'userName') setUserName(value)
    else setPassword(value)
    setFieldErrors((current) => {
      const next = { ...current }
      delete next[field]
      return next
    })
  }

  return (
    <div className="login-page">
      <Card className="login-card">
        <div className="login-brand">
          <span className="brand-mark"><BuildingRegular /></span>
          <div><strong>MGC</strong><span>Owners Association</span></div>
        </div>
        <p className="eyebrow">MANAGEMENT PORTAL</p>
        <h1>Welcome back</h1>
        <p className="login-subtitle">Sign in to manage your community.</p>
        {error && <div className="error-banner" role="alert">{error}</div>}
        <form className="login-form" noValidate onSubmit={(event) => void submit(event)}>
          <label>
            <span className="form-field-label">Username<span className="required-mark" aria-hidden="true"> *</span></span>
            <Input
              autoComplete="username"
              aria-invalid={Boolean(fieldErrors.userName)}
              aria-required="true"
              aria-describedby={fieldErrors.userName ? 'login-username-error' : undefined}
              value={userName}
              onChange={(_, data) => updateField('userName', data.value)}
            />
            {fieldErrors.userName && <span className="field-error" id="login-username-error" role="alert">{fieldErrors.userName}</span>}
          </label>
          <label>
            <span className="form-field-label">Password<span className="required-mark" aria-hidden="true"> *</span></span>
            <Input
              autoComplete="current-password"
              type="password"
              aria-invalid={Boolean(fieldErrors.password)}
              aria-required="true"
              aria-describedby={fieldErrors.password ? 'login-password-error' : undefined}
              value={password}
              onChange={(_, data) => updateField('password', data.value)}
            />
            {fieldErrors.password && <span className="field-error" id="login-password-error" role="alert">{fieldErrors.password}</span>}
          </label>
          <Button appearance="primary" type="submit" disabled={busy}>{busy ? <Spinner size="tiny" /> : 'Sign in'}</Button>
        </form>
        <p className="login-note">Access is provided by your association administrator.</p>
      </Card>
    </div>
  )
}
