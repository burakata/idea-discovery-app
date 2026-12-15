import { useEffect, useRef, useState } from 'react'
import type { Lang } from '../languages'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { Welcome } from './Welcome'
import { Pill } from '../components/Pill'
import { PublicPage } from '../components/PublicPage'
import { useStore } from '../state/store'
import { useT } from '../strings'
import { useDemoT } from '../strings/demo'
import { RequestLinkForm } from './RequestLinkForm'
import styles from './Public.module.css'

// Demo only: a visitor who has no email invitation can still look around.
function TryDemo() {
  const { demoSignIn } = useStore()
  const { sample } = useDemoT()
  return (
    <Card className={styles.card}>
      <div>
        <Pill tone="amber">{sample.tag}</Pill>
      </div>
      <h2>{sample.tryTitle}</h2>
      <p className={styles.lead}>{sample.tryExplain}</p>
      <div>
        <Button variant="primary" iconRight="arrowRight" onClick={demoSignIn}>
          {sample.tryButton}
        </Button>
      </div>
    </Card>
  )
}

// The first screen when nobody is signed in. It says what the app is for and
// shows nothing about any project or client.
export default function Home({ destination }: { destination?: string }) {
  const { notice } = useStore()
  const { t } = useT()
  const [chosen, setChosen] = useState<Lang | null>(null)

  const [view, setView] = useState<'initial' | 'signIn' | 'back'>('initial')
  const welcome = !destination && view !== 'signIn'
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => {
    if (view !== 'initial') heading.current?.focus()
  }, [view])

  return (
    <PublicPage welcome={welcome} onLanguageChange={setChosen}>
      {notice && <NoticeBox tone="amber">{t.notices[notice]}</NoticeBox>}
      {__DEMO__ && <TryDemo />}
      {/* Keep the pending code and resend timer when someone goes back to read the example. */}
      {(destination || view !== 'initial') && (
        <div hidden={welcome}>
          <Card className={styles.card}>
            <h1 ref={welcome ? undefined : heading} tabIndex={-1}>{t.auth.signIn.title}</h1>
            <RequestLinkForm destination={destination} chosen={chosen} />
            <p className={styles.small}>{t.auth.home.invitationNote}</p>
            {!destination && (
              <Button variant="quiet" icon="back" onClick={() => setView('back')}>
                {t.auth.home.back}
              </Button>
            )}
          </Card>
        </div>
      )}
      {welcome && <Welcome heading={heading} onSignIn={() => setView('signIn')} />}
    </PublicPage>
  )
}
