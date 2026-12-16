import { useState, type ReactNode } from 'react'
import { Icon } from './Icon'
import styles from './StatementCard.module.css'

export interface ReactionView {
  key: string
  name: string
  kind: 'right' | 'notRight'
  label: string
  correction?: ReactNode
  // Said of a person who has left the project, such as "no longer in this project".
  note?: string
  // Set when the answer was given to words that have since changed.
  earlier?: { label: string; text: string }
}

interface Props {
  text: string
  // A quiet line under the text: where it came from, and who said it.
  meta?: string
  needsReview?: string
  // Shown on every early interpretation until it is confirmed, so an answer never looks like a decision.
  status?: string
  // Who confirmed it, and when. Always shown.
  confirmation?: string
  reactions?: ReactionView[]
  // What it rests on, behind a heading that opens it; closed so the card stays calm.
  sources?: { label: string; content: ReactNode }
  children?: ReactNode
}

export function StatementCard({ text, meta, needsReview, status, confirmation, reactions = [], sources, children }: Props) {
  const [showSources, setShowSources] = useState(false)
  return (
    <li>
      {needsReview && <p className={styles.review}>{needsReview}</p>}
      <p className={styles.text}>{text}</p>
      {meta && <p className={styles.meta}>{meta}</p>}
      {confirmation && <p className={styles.confirmation}>{confirmation}</p>}
      {status && <p className={styles.status}>{status}</p>}
      {reactions.length > 0 && (
        <ul className={styles.reactions}>
          {reactions.map((reaction) => (
            <li
              key={reaction.key}
              className={`${styles[reaction.kind]} ${reaction.correction ? styles.withCorrection : ''}`}
            >
              <span className={styles.reaction}>
                <Icon name={reaction.kind === 'right' ? 'check' : 'close'} size={16} />
                <strong>{reaction.name}</strong>
                {reaction.label}
                {reaction.note && <span className={styles.note}>({reaction.note})</span>}
              </span>
              {reaction.earlier && (
                <p className={styles.earlier}>
                  {reaction.earlier.label} <q>{reaction.earlier.text}</q>
                </p>
              )}
              {reaction.correction && <div className={styles.correction}>{reaction.correction}</div>}
            </li>
          ))}
        </ul>
      )}
      {sources && (
        <div className={styles.sources}>
          <button
            type="button"
            className={styles.sourcesToggle}
            aria-expanded={showSources}
            onClick={() => setShowSources(!showSources)}
          >
            {sources.label}
            <span className={styles.chevron}>
              <Icon name="chevron" size={16} />
            </span>
          </button>
          {showSources && <div className={styles.sourcesBody}>{sources.content}</div>}
        </div>
      )}
      {children && <div className={styles.actions}>{children}</div>}
    </li>
  )
}
