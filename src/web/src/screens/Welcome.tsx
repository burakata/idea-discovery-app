import type { Ref } from 'react'
import { Button } from '../components/Button'
import { Icon } from '../components/Icon'
import { useT } from '../strings'
import styles from './Welcome.module.css'

function ExampleConversation() {
  const { t } = useT()
  const copy = t.auth.home
  return (
    <section className={styles.example}>
      <h2 className={styles.label}>{copy.example}</h2>
      <div className={styles.bubble}>
        <strong>{t.roles.assistant}</strong>
        <p>{copy.question}</p>
      </div>
      <div className={styles.bubble}>
        <strong>{copy.you}</strong>
        <p>{copy.answer}</p>
      </div>
      <p className={styles.audience}>{copy.audience}</p>
    </section>
  )
}

export function Welcome({ heading, onSignIn }: {
  heading: Ref<HTMLHeadingElement>
  onSignIn: () => void
}) {
  const { t } = useT()
  const copy = t.auth.home
  return (
    <div>
      <div className={styles.hero}>
        <div>
          <p className={styles.label}><Icon name="lock" size={21} />{copy.access}</p>
          <h1 ref={heading} tabIndex={-1}>{copy.title}</h1>
          <p className={styles.intro}>{copy.intro}</p>
          <div className={styles.actions}>
            <Button variant="primary" iconRight="arrowRight" onClick={onSignIn}>
              {t.auth.signIn.title}
            </Button>
            <a href="#steps">{copy.how}</a>
          </div>
          <p className={styles.guidance}>{copy.firstVisit}</p>
        </div>
        <ExampleConversation />
      </div>
      <ol className={styles.steps} id="steps" tabIndex={-1} aria-label={copy.how}>
        {copy.steps.map(({ title, detail }, index) => (
          <li key={title}>
            <b aria-hidden="true">{index + 1}</b>
            <div>
              <h2>{title}</h2>
              <p>{detail}</p>
            </div>
          </li>
        ))}
      </ol>
    </div>
  )
}
