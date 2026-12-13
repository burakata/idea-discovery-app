import { useEffect, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Page } from '../components/AppShell'
import { Button } from '../components/Button'
import { Empty, NoticeBox } from '../components/Card'
import { JobFlow } from '../components/JobFlow'
import { TranslationLine } from '../components/MessageBubble'
import { Pill } from '../components/Pill'
import type { IdeaPageContent, Room } from '../state/context'
import { roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { hasPrintContent, printGroups } from './printRules'
import { formatDate } from './summaryRules'
import { useSharedSummary } from './useSharedSummary'
import styles from './Print.module.css'

// The print version, for every member: the idea and the shared summary on one page, in the
// reader's language, with every unconfirmed part labelled as on screen.
export default function Print() {
  const room = useOutletContext<Room>()
  const { me } = useStore()
  return <PrintPage key={`${room.id}-${me?.id ?? ''}`} room={room} />
}

function PrintPage({ room }: { room: Room }) {
  const { loadIdea } = useStore()
  const { t, lang, pick } = useT()
  // Null = could not be read. Nothing is shown until both are in: a half page never prints as whole.
  const [content, setContent] = useState<IdeaPageContent | null | undefined>()
  const { statements, failed } = useSharedSummary(room.id)
  useEffect(() => {
    let current = true
    loadIdea(room.id).then(
      (idea) => current && setContent(idea),
      () => current && setContent(null),
    )
    return () => {
      current = false
    }
    // Read once per project and viewer: the demo's loads change identity with its state.
  }, [room.id])

  const groupTitles = { confirmed: t.summary.confirmed, early: t.summary.early, open: t.summary.open }
  const read = content === null || failed ? null : content && statements ? { statements } : undefined

  return (
    <Page narrow>
      <div className={styles.controls}>
        <Button variant="quiet" icon="back" to={roomPath(room.id)}>
          {t.print.back}
        </Button>
        {read && (
          <Button variant="primary" onClick={() => window.print()}>
            {t.print.button}
          </Button>
        )}
      </div>
      {read === undefined && <p role="status">{t.app.loading}</p>}
      {read === null && <NoticeBox tone="amber">{t.print.loadFailed}</NoticeBox>}
      {read && content && (
        <article className={styles.sheet}>
          <header>
            <h1>{pick(room.title).text}</h1>
            <p>{pick(room.intro).text}</p>
            <p className={styles.small}>{fill(t.print.date, { date: formatDate(new Date().toISOString(), lang) })}</p>
          </header>

          {!hasPrintContent(content, read.statements.length > 0) && <Empty>{t.idea.empty}</Empty>}

          {content.jobFlow.length > 0 && (
            <section>
              <h2>{t.idea.flowTitle}</h2>
              <Pill tone="amber">{t.status.needsConfirmation}</Pill>
              <JobFlow
                steps={content.jobFlow.map((step) => ({
                  id: step.id,
                  icon: step.icon,
                  who: pick(step.who).text,
                  what: pick(step.what).text,
                  unknown: step.unknown,
                }))}
                unknownLabel={t.idea.unknownStep}
              />
            </section>
          )}

          {content.understanding.length > 0 && (
            <section>
              <h2>{t.idea.understandingTitle}</h2>
              <Pill tone="amber">{t.status.needsConfirmation}</Pill>
              {content.understanding.map((paragraph, index) => (
                <p key={index}>{pick(paragraph).text}</p>
              ))}
            </section>
          )}

          {printGroups(read.statements, lang).map(({ group, statements }) => (
            <section key={group}>
              <h2>{groupTitles[group]}</h2>
              {group === 'early' && <p className={styles.small}>{t.print.tellUs}</p>}
              <ul className={styles.items}>
                {statements.map((statement) => (
                  <li key={statement.id}>
                    <p>
                      {statement.number}. {statement.text}
                    </p>
                    {statement.confirmed && (
                      <p className={styles.small}>
                        {fill(t.summary.confirmedBy, {
                          name: statement.confirmed.name || t.roles.consultant,
                          date: formatDate(statement.confirmed.at, lang),
                        })}
                      </p>
                    )}
                    {group === 'early' && <p className={styles.small}>{t.summary.awaiting}</p>}
                    {statement.reactions.map((reaction, index) => (
                      <div key={index} className={styles.small}>
                        <strong>{reaction.name}</strong>
                        {reaction.left && ` (${t.discussion.left})`}:{' '}
                        {reaction.kind === 'right' ? t.summary.right : t.summary.notRight}
                        {reaction.earlier && (
                          <>
                            {' '}
                            {t.summary.earlier} <q>{reaction.earlier}</q>
                          </>
                        )}
                        {reaction.correction && (
                          <>
                            <p lang={reaction.correction.language}>{reaction.correction.text}</p>
                            {reaction.correction.translation && (
                              <TranslationLine
                                label={t.discussion.translated}
                                text={reaction.correction.translation}
                              />
                            )}
                          </>
                        )}
                      </div>
                    ))}
                  </li>
                ))}
              </ul>
            </section>
          ))}

          {content.similarBusinesses.length > 0 && (
            <section>
              <h2>{t.idea.similarTitle}</h2>
              <Pill>{t.status.examplesOnly}</Pill>
              <p className={styles.small}>{t.idea.similarSub}</p>
              <ul className={styles.items}>
                {content.similarBusinesses.map((business, index) => (
                  <li key={index}>
                    <p>{pick(business.how).text}</p>
                    <p className={styles.small}>{pick(business.name).text}</p>
                  </li>
                ))}
              </ul>
            </section>
          )}
        </article>
      )}
    </Page>
  )
}
