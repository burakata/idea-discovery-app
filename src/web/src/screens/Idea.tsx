import { useContext, useEffect, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Page, RoomSummaryContext } from '../components/AppShell'
import { Button } from '../components/Button'
import { Card, Empty, NoticeBox, SectionTitle } from '../components/Card'
import { HeroArt } from '../components/HeroArt'
import { Icon } from '../components/Icon'
import { JobFlow } from '../components/JobFlow'
import { TranslationLine } from '../components/MessageBubble'
import { Pill } from '../components/Pill'
import type { IdeaPageContent, Room, RoomMessage } from '../state/context'
import { hasDiscussion, roomPath, shownConversation, showsHeroImage } from '../state/roomRules'
import { useStore } from '../state/store'
import { readDraft } from '../state/unsentText'
import { ownerStep } from './ideaRules'
import { hasPrintContent } from './printRules'
import { fill, useT } from '../strings'
import styles from './Idea.module.css'

// Remount on project, person, discussion or saved language changes. Only keep the latest
// public message. The question itself stays in the discussion, where the owner can answer.
function OwnerAction({ room, userId }: { room: Room; userId: string }) {
  const { t, translationOf } = useT()
  const { readMessages } = useStore()
  const summary = useContext(RoomSummaryContext)
  const conversation = shownConversation(room.conversations)
  const number = conversation?.state === 'active' ? conversation.number : undefined
  const [hasDraft] = useState(() => {
    if (number === undefined) return false
    const draft = readDraft({ userId, projectId: room.id, number })
    return !!(draft.choice || draft.text.trim())
  })
  const [messages, setMessages] = useState<RoomMessage[] | null>()
  useEffect(() => {
    if (number === undefined || hasDraft) return
    let current = true
    readMessages(room.id, number).then(
      (page) => current && setMessages(page.messages.slice(-1)),
      () => current && setMessages(null),
    )
    return () => { current = false }
  }, [room.id, number, hasDraft, readMessages])

  const step = ownerStep(userId, conversation, hasDraft, messages, summary)
  if (step.kind === 'loading') return <p role="status">{t.app.loading}</p>
  const review = step.kind === 'check' || step.kind === 'summary'
  const message = step.kind === 'question' ? step.message : null
  const translation = message && translationOf({ lang: message.language, text: message.text, translation: message.translation ?? undefined })
  const question = step.kind === 'question' || step.kind === 'start'
  const label = review ? t.idea.seeSummary : step.kind === 'caughtUp' ? t.idea.read : t.idea[step.kind]
  return (
    <Card className={styles.next}>
      {question && (
        <p className={styles.eyebrow}>{message ? t.idea.nextQuestion : t.idea.startHere}</p>
      )}
      {message && (
        <div className={styles.preview}>
          <span className={styles.by}>
            {message.authorRole === 'assistant' ? t.roles.assistant : message.authorName || t.roles.consultant}
          </span>
          <p className={styles.prompt} lang={message.language}>{message.text}</p>
          {translation && <TranslationLine {...translation} />}
        </div>
      )}
      {step.kind === 'start' && <p className={styles.prompt}>{t.discussion.firstPrompt}</p>}
      {step.kind === 'check' && (
        <p className={styles.prompt}>
          {step.count === 1 ? t.idea.checkOne : fill(t.idea.checkMany, { count: String(step.count) })}
        </p>
      )}
      {question && <p className={styles.by}>{t.idea.replyHint}</p>}
      {step.kind === 'resume' && <p>{t.idea.resumeHint}</p>}
      {step.kind === 'check' && <p className={styles.by}>{t.idea.reviewHint}</p>}
      {step.kind === 'caughtUp' && <p>{t.idea.caughtUp}</p>}
      <Button
        variant={step.kind === 'caughtUp' ? 'quiet' : 'primary'}
        iconRight="arrowRight"
        to={roomPath(room.id, review ? 'summary' : 'discussion')}
      >
        {label}
      </Button>
    </Card>
  )
}

// The idea page, the same for every project and both builds: the project's own title,
// introduction and content, and the app's own text around them.
export default function Idea() {
  const room = useOutletContext<Room>()
  const { t, pick } = useT()
  const { projectImageUrl, loadIdea, me, languageSaves } = useStore()
  const summary = useContext(RoomSummaryContext)
  const owner = me && !me.isConsultant ? me : null
  const conversation = shownConversation(room.conversations)
  // The version that failed to load: that image is replaced by the illustration.
  const [failedVersion, setFailedVersion] = useState<string | null>(null)

  // The page's own content, read for this project. Until it is read, or when it cannot be, the page
  // says so: never an empty page that reads as "nothing here".
  const [read, setRead] = useState<{ summary: typeof summary; content: IdeaPageContent | null }>()
  useEffect(() => {
    if (!summary) return
    let current = true
    loadIdea(room.id, summary).then(
      (content) => current && setRead({ summary, content }),
      () => current && setRead({ summary, content: null }),
    )
    return () => {
      current = false
    }
    // The demo's loadIdea changes identity with its state, and the page then reads again.
  }, [room.id, summary, loadIdea])
  const content = summary && (read?.summary === summary ? read.content : undefined)
  const printable = !!content && hasPrintContent(content, content.hasStatements)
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
        <div className={styles.intro}>
          <div>
            {owner && <p className={styles.welcome}>{fill(t.idea.welcome, { name: owner.displayName })}</p>}
            <h1>{pick(room.title).text}</h1>
          </div>
          <p className={styles.lead}>{pick(room.intro).text}</p>
          {owner ? (
            <OwnerAction
              key={JSON.stringify([owner.id, room.id, conversation?.number, conversation?.state, languageSaves])}
              room={room}
              userId={owner.id}
            />
          ) : hasDiscussion(room) && (
            <div className={styles.actions}>
              <Button variant="primary" iconRight="arrowRight" to={roomPath(room.id, 'discussion')}>
                {t.idea.join}
              </Button>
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

      <div className={styles.tools}>
        <details className={styles.guide}>
          <summary>{t.idea.how}</summary>
          <div className={styles.two}>
            <div>
              <h2 className={styles.cardTitle}>{t.idea.purposeTitle}</h2>
              <ul className={styles.list}>
                {t.idea.purposePoints.map((item, index) => (
                  <li key={index} className={styles.bullet}>
                    {item}
                  </li>
                ))}
              </ul>
            </div>
            <div>
              <h2 className={styles.cardTitle}>{t.idea.notYetTitle}</h2>
              <ul className={styles.list}>
                {t.idea.notYetPoints.map((item, index) => (
                  <li key={index} className={styles.no}>
                    <Icon name="close" size={18} />
                    {item}
                  </li>
                ))}
              </ul>
            </div>
          </div>
        </details>
        {printable && (
          <Button variant="quiet" to={roomPath(room.id, 'print')}>
            {t.idea.print}
          </Button>
        )}
      </div>

      {content === undefined && <p role="status">{t.app.loading}</p>}
      {content === null && <NoticeBox tone="amber">{t.idea.loadFailed}</NoticeBox>}
      {content && (!owner || steps.length > 0) && (
        <>
          <SectionTitle
            title={t.idea.flowTitle}
            sub={steps.length > 0 ? t.idea.flowSub : undefined}
            aside={steps.length > 0 && needsConfirmation}
          />
          {steps.length > 0 ? (
            <JobFlow steps={steps} unknownLabel={t.idea.unknownStep} />
          ) : (
            <Empty>{t.idea.empty}</Empty>
          )}
        </>
      )}

      {content && (!owner || content.understanding.length > 0) && (
        <>
          <SectionTitle
            title={t.idea.understandingTitle}
            sub={content.understanding.length > 0 ? t.idea.understandingSub : undefined}
            aside={content.understanding.length > 0 && needsConfirmation}
          />
          {content.understanding.length > 0 ? (
            <>
              <div className={styles.reading}>
                {content.understanding.map((paragraph, index) => (
                  <p key={index}>{pick(paragraph).text}</p>
                ))}
              </div>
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
        </>
      )}

      {content && (!owner || content.openQuestions.length > 0) && (
        <>
          <SectionTitle
            title={t.idea.unclearTitle}
            sub={content.openQuestions.length > 0 ? t.idea.unclearSub : undefined}
          />
          {content.openQuestions.length > 0 ? (
            <ul className={styles.list}>
              {content.openQuestions.map((item, index) => (
                <li key={index} className={styles.point}>
                  <Icon name="question" size={18} />
                  {pick(item).text}
                </li>
              ))}
            </ul>
          ) : (
            <Empty>{t.idea.empty}</Empty>
          )}
        </>
      )}

      {content && (!owner || content.similarBusinesses.length > 0) && (
        <>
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
