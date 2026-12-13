import { useEffect, useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { ApiError, type ErrorKey } from '../api/client'
import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { TextInput } from '../components/Field'
import type { Lang } from '../languages'
import { validSignInEmail } from '../state/sessionRules'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { DemoNoEmail } from './DemoNoEmail'
import { forgetSignInToken } from './signInLink'
import styles from './Public.module.css'

// The same confirmation and countdown for every address, including a silent rate limit.
export function RequestLinkForm({ destination, chosen }: { destination?: string; chosen: Lang | null }) {
  const { requestLink, redeem } = useStore()
  const { t } = useT()
  const copy = t.auth.home
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [sentTo, setSentTo] = useState('')
  const [retryAt, setRetryAt] = useState(0)
  const [remaining, setRemaining] = useState(0)
  const [code, setCode] = useState('')
  const [enterCode, setEnterCode] = useState(false)
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState<ErrorKey | null>(null)
  const [invalid, setInvalid] = useState(false)
  const address = email.trim()
  const waiting = remaining > 0 && address.toLowerCase() === sentTo.toLowerCase()

  useEffect(() => {
    if (!retryAt) return
    const timer = window.setInterval(() => {
      const left = Math.max(0, Math.ceil((retryAt - Date.now()) / 1000))
      setRemaining(left)
      if (!left) window.clearInterval(timer)
    }, 1000)
    return () => window.clearInterval(timer)
  }, [retryAt])

  const ask = async () => {
    if (waiting || busy) return
    if (!validSignInEmail(address)) {
      setInvalid(true)
      return
    }
    setBusy(true)
    setFailed(null)
    try {
      await requestLink(address, destination)
      setSentTo(address)
      setRetryAt(Date.now() + 60_000)
      setRemaining(60)
      setCode('')
      setInvalid(false)
      setEnterCode(true)
    } catch (failure) {
      setFailed(failure instanceof ApiError ? failure.key : 'generic')
    } finally {
      setBusy(false)
    }
  }

  const submit = async (event: FormEvent) => {
    event.preventDefault()
    if (busy) return
    if (!enterCode) return ask()
    if (!/^\d{6}$/.test(code)) {
      setInvalid(true)
      return
    }
    setBusy(true)
    setFailed(null)
    try {
      await redeem({ email: sentTo, code }, chosen)
      forgetSignInToken()
      navigate('/', { replace: true, state: { destination } })
    } catch (failure) {
      setFailed(failure instanceof ApiError ? failure.key : 'generic')
      setBusy(false)
    }
  }

  const retry = waiting ? fill(copy.countdown, { seconds: String(remaining) }) : copy.askAgain
  const message = failed === 'linkNotValid' ? copy.codeError : failed && t.errors[failed]
  const error = invalid ? (enterCode ? copy.codeFormat : address ? copy.emailInvalid : copy.emailMissing) : message
  const feedback = error && <p id="sign-in-error" role="alert" className={styles.error}>{error}</p>

  return (
    <form className={styles.form} onSubmit={submit} noValidate>
      {enterCode ? (
        <>
          <div role="status">
            {__DEMO__ ? <DemoNoEmail requested /> : (
              <NoticeBox title={copy.sentTitle}>{fill(copy.sent, { email: sentTo })}</NoticeBox>
            )}
          </div>
          <label htmlFor="sign-in-code">{copy.codeLabel}</label>
          <TextInput
            id="sign-in-code"
            autoComplete="one-time-code"
            inputMode="numeric"
            pattern="[0-9]{6}"
            dir="ltr"
            value={code}
            onChange={(event) => {
              setCode(event.target.value.replace(/[\s-]/g, ''))
              setInvalid(false)
              setFailed(null)
            }}
            aria-invalid={invalid || failed === 'linkNotValid'}
            aria-describedby={error ? 'sign-in-error' : 'sign-in-code-hint'}
          />
          <p id="sign-in-code-hint" className={styles.small}>{copy.codeHint}</p>
          {feedback}
          <Button variant="primary" iconRight="arrowRight" type="submit" disabled={busy}>
            {t.auth.signIn.button}
          </Button>
          <div className={styles.actions}>
            <Button size="sm" disabled={waiting || busy} onClick={() => void ask()}>{retry}</Button>
            <Button variant="quiet" size="sm" disabled={busy} onClick={() => {
              setCode('')
              setFailed(null)
              setInvalid(false)
              setEnterCode(false)
            }}>{copy.changeEmail}</Button>
          </div>
          {!__DEMO__ && <p className={styles.small}>{copy.sentHint}</p>}
        </>
      ) : (
        <>
          {__DEMO__ && <DemoNoEmail />}
          <label htmlFor="sign-in-email">{copy.emailLabel}</label>
          <TextInput
            id="sign-in-email"
            type="email"
            name="email"
            autoComplete="email"
            inputMode="email"
            value={email}
            disabled={busy}
            onChange={(event) => {
              setEmail(event.target.value)
              setInvalid(false)
              setFailed(null)
            }}
            aria-invalid={invalid}
            aria-describedby={error ? 'sign-in-error' : undefined}
          />
          {feedback}
          <Button variant="primary" icon="send" type="submit" disabled={busy || waiting}>
            {waiting ? retry : copy.submit}
          </Button>
          {sentTo && (
            <Button variant="quiet" disabled={busy} onClick={() => {
              setEmail(sentTo)
              setInvalid(false)
              setFailed(null)
              setEnterCode(true)
            }}>{copy.backToCode}</Button>
          )}
        </>
      )}
    </form>
  )
}
