import { Button } from '../components/Button'
import { Card } from '../components/Card'
import { PublicPage } from '../components/PublicPage'
import { useStore } from '../state/store'
import { useT } from '../strings'
import styles from './Public.module.css'

// The app opened and the server did not say who is signed in. It shows nothing about any
// project, and never says the person is signed out.
export default function CouldNotConnect() {
  const { retryStart } = useStore()
  const { t } = useT()

  return (
    <PublicPage>
      <Card className={styles.card}>
        <div role="alert" className={styles.card}>
          <h1>{t.connect.title}</h1>
          <p className={styles.lead}>{t.connect.help}</p>
        </div>
        <div>
          <Button variant="primary" onClick={() => void retryStart?.()}>
            {t.app.tryAgain}
          </Button>
        </div>
      </Card>
    </PublicPage>
  )
}
