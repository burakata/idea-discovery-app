import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { ApiError, type ErrorKey } from '../api/client'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { PublicPage } from '../components/PublicPage'
import type { Lang } from '../languages'
import { StoreContext } from '../state/context'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { useDemoT } from '../strings/demo'
import { RequestLinkForm } from './RequestLinkForm'
import { forgetSignInToken, signInDestination, takeSignInToken } from './signInLink'
import styles from './Public.module.css'

// Demo only: the real page opens from an emailed link; the demo has none.
function SampleNote() {
  const { sample } = useDemoT()
  return (
    <NoticeBox tone="amber" title={sample.linkTitle}>
      {sample.linkExplain}
    </NoticeBox>
  )
}

// Where the emailed link lands. Opening the link changes nothing: the token is
// used only when the person presses "Sign in".
export default function SignIn() {
  const store = useStore()
  const [chosen, setChosen] = useState<Lang | null>(null)
  // With an account already open, preview the language locally until the visitor
  // decides which account to use. Only that account gets the change.
  const page = store.me ? { ...store, language: chosen ?? store.language, setLanguage: setChosen } : store
  const continueCurrent = () => {
    if (chosen && chosen !== store.language) store.setLanguage(chosen)
  }
  return (
    <StoreContext.Provider value={page}>
      <SignInPage chosen={chosen} onLanguageChange={setChosen} continueCurrent={continueCurrent} />
    </StoreContext.Provider>
  )
}

function SignInPage({ chosen, onLanguageChange, continueCurrent }: {
  chosen: Lang | null
  onLanguageChange: (lang: Lang) => void
  continueCurrent: () => void
}) {
  const { redeem, me } = useStore()
  const { t } = useT()
  const navigate = useNavigate()
  // Taken out of the address at once; see signInLink.ts.
  const [token] = useState(() => takeSignInToken())
  const [destination] = useState(signInDestination)
  const [phase, setPhase] = useState<'ready' | 'working' | 'invalid'>(!__DEMO__ && !token ? 'invalid' : 'ready')
  const [error, setError] = useState<ErrorKey | null>(null)

  const proceed = () => {
    forgetSignInToken()
    navigate('/', { replace: true, state: { destination } })
  }

  const signIn = async () => {
    setPhase('working')
    setError(null)
    try {
      await redeem(token, chosen)
      proceed()
    } catch (failure) {
      const api = failure instanceof ApiError ? failure : new ApiError(0, null)
      if (api.code === 'link_not_valid') {
        // The link was used, has expired or never existed.
        forgetSignInToken()
        setPhase('invalid')
      } else {
        // The server did not judge the link (no connection, too many tries): try again.
        setError(api.key)
        setPhase('ready')
      }
    }
  }

  return (
    <PublicPage onLanguageChange={me ? undefined : onLanguageChange}>
      {me ? (
        <Card className={styles.card}>
          <h1>{fill(t.auth.signIn.welcome, { name: me.displayName })}</h1>
          <p className={styles.lead}>{t.auth.signIn.alreadyIn}</p>
          <Button variant="primary" iconRight="arrowRight" disabled={phase === 'working'} onClick={() => {
            continueCurrent()
            proceed()
          }}>
            {t.auth.signIn.continue}
          </Button>
          {phase === 'invalid' ? (
            <>
              <p role="status" className={styles.small}>{t.auth.signIn.keepSession}</p>
              <RequestLinkForm destination={destination} chosen={chosen} onSignedIn={proceed} />
            </>
          ) : (
            <>
              <p className={styles.small}>{t.auth.signIn.switchHelp}</p>
              {error && <p role="alert" className={styles.error}>{t.errors[error]}</p>}
              <Button variant="secondary" disabled={phase === 'working'} onClick={signIn}>
                {t.auth.signIn.switch}
              </Button>
            </>
          )}
        </Card>
      ) : phase === 'invalid' ? (
        <Card className={styles.card}>
          <h1>{t.auth.signIn.invalidTitle}</h1>
          <p role="alert" className={styles.lead}>
            {t.errors.linkNotValid}
          </p>
          <p className={styles.lead}>{t.auth.signIn.invalidHelp}</p>
          <RequestLinkForm destination={destination} chosen={chosen} onSignedIn={proceed} />
        </Card>
      ) : (
        <Card className={styles.card}>
          {__DEMO__ && <SampleNote />}
          <h1>{t.auth.signIn.title}</h1>
          <p className={styles.lead}>{t.auth.signIn.explain}</p>
          {error && (
            <p role="alert" className={styles.error}>
              {t.errors[error]}
            </p>
          )}
          <div>
            <Button variant="primary" iconRight="arrowRight" disabled={phase === 'working'} onClick={signIn}>
              {t.auth.signIn.button}
            </Button>
          </div>
        </Card>
      )}
    </PublicPage>
  )
}
