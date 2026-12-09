import type { SourceMessage } from '../state/context'
import { TranslationLine } from '../components/MessageBubble'
import { useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import styles from './SourceList.module.css'

// The messages a statement or a suggestion rests on, for Burak: each as written, with who wrote it
// and when, and its translation beneath when it is not in his language. Never shown to owners.
export function SourceList({ sources }: { sources: SourceMessage[] }) {
  const { t, time, translationOf } = useT()
  if (sources.length === 0) return null

  const who = (source: SourceMessage) =>
    source.authorRole === 'former participant'
      ? [source.authorName || c.queue.formerParticipant, time(source.createdAt)]
      : [source.authorName, t.roles[source.authorRole], time(source.createdAt)]

  return (
    <ul className={styles.list}>
      {sources.map((source) => {
        const translation = translationOf({
          lang: source.language,
          text: source.text,
          translation: source.translation ?? undefined,
        })
        return (
          <li key={source.messageId} className={styles.item}>
            <p className={styles.meta}>{who(source).join(' · ')}</p>
            {/* The translation belongs to the quoted message, under the same bar. */}
            <div className={styles.quote}>
              <blockquote lang={source.language}>{source.text}</blockquote>
              {translation && <TranslationLine {...translation} />}
            </div>
          </li>
        )
      })}
    </ul>
  )
}
