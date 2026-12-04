import { useEffect, useState } from 'react'
import { useLocation, useNavigate } from 'react-router-dom'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { PublicPage } from '../components/PublicPage'
import type { PrivacyContact } from '../state/context'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { useDemoT } from '../strings/demo'
import styles from './Public.module.css'
import { cameFromWithinApp } from './privacyBack'

// Demo only: the name and address are invented, and nothing leaves the browser.
function SampleNote() {
  const { preview, privacy } = useDemoT()
  return (
    <NoticeBox tone="amber" title={preview.label}>
      {privacy.note}
    </NoticeBox>
  )
}

// The privacy notice: open to anyone, signed in or out, with no "accept" step. The
// text is in the strings files; only who is responsible and how to reach them come
// from the server's settings.
export default function Privacy() {
  const { privacyContact } = useStore()
  const { t } = useT()
  const p = t.privacy
  const navigate = useNavigate()
  const location = useLocation()
  const [contact, setContact] = useState<PrivacyContact | 'failed' | null>(null)

  useEffect(() => {
    let current = true
    privacyContact().then(
      (loaded) => current && setContact(loaded),
      () => current && setContact('failed'),
    )
    return () => {
      current = false
    }
    // The demo's store functions change identity with its state; the contact does not change.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const known = contact !== null && contact !== 'failed' ? contact : null

  return (
    <PublicPage>
      <div>
        {/* Back to where the person came from in the app (the room, say); the home page when this was the first page they opened. */}
        {cameFromWithinApp(location.key) ? (
          <Button variant="quiet" size="sm" icon="back" onClick={() => navigate(-1)}>
            {p.back}
          </Button>
        ) : (
          <Button variant="quiet" size="sm" icon="back" to="/">
            {p.back}
          </Button>
        )}
      </div>
      {__DEMO__ && <SampleNote />}
      <Card className={styles.card}>
        <h1>{p.title}</h1>
        <p className={styles.small}>{p.updated}</p>
        <p className={styles.lead}>{p.intro}</p>

        <section className={styles.section}>
          <h2>{p.responsibleTitle}</h2>
          {contact === 'failed' && (
            <p role="alert" className={styles.error}>
              {p.contactError}
            </p>
          )}
          {known && (
            <>
              <p className={styles.lead}>{fill(p.responsible, { name: known.name })}</p>
              <p className={styles.lead}>
                {p.contact}: <a href={`mailto:${known.email}`}>{known.email}</a>
              </p>
            </>
          )}
        </section>

        {p.sections.map((section) => (
          <section key={section.title} className={styles.section}>
            <h2>{section.title}</h2>
            {section.paragraphs.map((text) => (
              <p key={text} className={styles.lead}>
                {text}
              </p>
            ))}
            {section.points.length > 0 && (
              <ul className={styles.points}>
                {section.points.map((text) => (
                  <li key={text}>{text}</li>
                ))}
              </ul>
            )}
          </section>
        ))}
      </Card>
    </PublicPage>
  )
}
