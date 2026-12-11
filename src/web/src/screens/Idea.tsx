import { useEffect, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Page } from '../components/AppShell'
import { Button } from '../components/Button'
import { Card, Empty, NoticeBox, SectionTitle } from '../components/Card'
import { HeroArt } from '../components/HeroArt'
import { Icon } from '../components/Icon'
import { JobFlow } from '../components/JobFlow'
import { Pill } from '../components/Pill'
import type { IdeaPageContent, Room } from '../state/context'
import { hasDiscussion, roomPath, showsHeroImage } from '../state/roomRules'
import { useStore } from '../state/store'
import { hasPrintContent } from './printRules'
import { useT } from '../strings'
import styles from './Idea.module.css'

// The idea page, the same for every project and both builds: the project's own title,
// introduction and content, and the app's own text around them.
export default function Idea() {
  const room = useOutletContext<Room>()
  const { t, pick } = useT()
  const { projectImageUrl, loadIdea, loadSummary } = useStore()
  // The version that failed to load: that image is replaced by the illustration.
  const [failedVersion, setFailedVersion] = useState<string | null>(null)

  // The page's own content, read for this project. Until it is read, or when it cannot be, the page
  // says so: never an empty page that reads as "nothing here".
  const [read, setRead] = useState<{ id: string; content: IdeaPageContent | null } | null>(null)
  useEffect(() => {
    let current = true
    loadIdea(room.id).then(
      (content) => current && setRead({ id: room.id, content }),
      () => current && setRead({ id: room.id, content: null }),
    )
    return () => {
      current = false
    }
    // The demo's loadIdea changes identity with its state, and the page then reads again.
  }, [room.id, loadIdea])
  const content = read?.id === room.id ? read.content : undefined
  // The summary counts towards the print version too, confirmed statements included.
  const [summaryOfRoom, setSummaryOfRoom] = useState<{ id: string; has: boolean } | null>(null)
  useEffect(() => {
    let current = true
    loadSummary(room.id).then(
      (statements) => current && setSummaryOfRoom({ id: room.id, has: statements.length > 0 }),
      () => {},
    )
    return () => {
      current = false
    }
    // Read once per project: the demo's loadSummary changes identity with its state.
  }, [room.id])
  const printable =
    !!content && hasPrintContent(content, summaryOfRoom?.id === room.id && summaryOfRoom.has)
  const heroVersion = showsHeroImage(room.imageVersion, failedVersion) ? room.imageVersion : null
  const needsConfirmation = <Pill tone="amber">{t.status.needsConfirmation}</Pill>

  const steps = (content?.jobFlow ?? []).map((step) => {
    return {
      id: step.id,
      icon: step.icon,
      who: pick(step.who).text,
      what: pick(step.what).text,
      unknown: step.unknown,
    }
  })

  return (
    <Page>
      <section className={styles.hero}>
        <div>
          <h1>{pick(room.title).text}</h1>
          <p className={styles.lead}>{pick(room.intro).text}</p>
          {(hasDiscussion(room) || printable) && (
            <div className={styles.actions}>
              {hasDiscussion(room) && (
                <Button variant="primary" iconRight="arrowRight" to={roomPath(room.id, 'discussion')}>
                  {t.idea.join}
                </Button>
              )}
              {printable && (
                <Button variant="quiet" to={roomPath(room.id, 'print')}>
                  {t.idea.print}
                </Button>
              )}
            </div>
          )}
        </div>
        <div className={`${styles.art} ${heroVersion ? styles.artPhoto : ''}`}>
          {heroVersion ? (
            <img
              className={styles.photo}
              src={projectImageUrl(room.id, heroVersion)}
              alt=""
              onError={() => setFailedVersion(heroVersion)}
            />
          ) : (
            <HeroArt />
          )}
        </div>
      </section>

      <div className={styles.two}>
        <Card>
          <h2 className={styles.cardTitle}>{t.idea.purposeTitle}</h2>
          <ul className={styles.list}>
            {t.idea.purposePoints.map((item, index) => (
              <li key={index} className={styles.bullet}>
                {item}
              </li>
            ))}
          </ul>
        </Card>
        <Card>
          <h2 className={styles.cardTitle}>{t.idea.notYetTitle}</h2>
          <ul className={styles.list}>
            {t.idea.notYetPoints.map((item, index) => (
              <li key={index} className={styles.no}>
                <Icon name="close" size={18} />
                {item}
              </li>
            ))}
          </ul>
        </Card>
      </div>

      {content === undefined && <p role="status">{t.app.loading}</p>}
      {content === null && <NoticeBox tone="amber">{t.idea.loadFailed}</NoticeBox>}
      {content && (
        <>
      <SectionTitle
        title={t.idea.flowTitle}
        sub={steps.length > 0 ? t.idea.flowSub : undefined}
        aside={steps.length > 0 && needsConfirmation} />
      {steps.length > 0 ? (
        <JobFlow steps={steps} unknownLabel={t.idea.unknownStep} />
      ) : (
        <Empty>{t.idea.empty}</Empty>
      )}

      <SectionTitle
        title={t.idea.understandingTitle}
        sub={content.understanding.length > 0 ? t.idea.understandingSub : undefined}
        aside={content.understanding.length > 0 && needsConfirmation}
      />
      {content.understanding.length > 0 ? (
        <>
          <Card>
            {content.understanding.map((paragraph, index) => (
              <p key={index}>{pick(paragraph).text}</p>
            ))}
          </Card>
          <div className={styles.note}>
            <NoticeBox title={t.idea.noteTitle}>{t.idea.note}</NoticeBox>
            <Button variant="quiet" iconRight="arrowRight" to={roomPath(room.id, 'summary')}>
              {t.idea.seeSummary}
            </Button>
          </div>
        </>
      ) : (
        <Empty>{t.idea.empty}</Empty>
      )}

      <SectionTitle
        title={t.idea.unclearTitle}
        sub={content.openQuestions.length > 0 ? t.idea.unclearSub : undefined}
      />
      {content.openQuestions.length > 0 ? (
        <Card>
          <ul className={styles.list}>
            {content.openQuestions.map((item, index) => (
              <li key={index} className={styles.point}>
                <Icon name="question" size={18} />
                {pick(item).text}
              </li>
            ))}
          </ul>
        </Card>
      ) : (
        <Empty>{t.idea.empty}</Empty>
      )}

      <SectionTitle
        title={t.idea.similarTitle}
        sub={content.similarBusinesses.length > 0 ? t.idea.similarSub : undefined}
        aside={content.similarBusinesses.length > 0 && <Pill>{t.status.examplesOnly}</Pill>}
      />
      {content.similarBusinesses.length > 0 ? (
        <>
          <div className={styles.similar}>
            {content.similarBusinesses.map((business, index) => (
              <Card key={index} className={styles.business}>
                <p className={styles.how}>{pick(business.how).text}</p>
                <div className={styles.brandRow}>
                  <Pill tone="neutral">{pick(business.name).text}</Pill>
                  {business.url && (
                    <a href={business.url} target="_blank" rel="noopener noreferrer">
                      {t.idea.visit}
                      <Icon name="external" size={16} />
                    </a>
                  )}
                </div>
              </Card>
            ))}
          </div>
          <p className={styles.question}>{t.idea.similarQuestion}</p>
        </>
      ) : (
        <Empty>{t.idea.empty}</Empty>
      )}
        </>
      )}
    </Page>
  )
}
