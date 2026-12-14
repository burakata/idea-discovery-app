import type { MessageQuestion } from '../state/context'
import { optionLabel } from '../state/questionRules'
import { useT } from '../strings'
import styles from './Question.module.css'

interface Props {
  question: MessageQuestion
  // The option picked, waiting at the message box to be sent.
  chosen?: string
  // Left out when this person cannot answer: the options are then read only.
  onChoose?: (optionId: string) => void
}

// The options beneath one of the assistant's questions, and who answered what, by name.
export function Question({ question, chosen, onChoose }: Props) {
  const { t, lang } = useT()
  const labels = { somethingElse: t.discussion.somethingElse, notDecided: t.discussion.notDecided }

  return (
    <div className={styles.question}>
      <ul className={styles.options} aria-label={t.discussion.answerOptions}>
        {question.options.map((option) => (
          <li key={option.id}>
            {onChoose ? (
              <button
                type="button"
                className={styles.option}
                aria-pressed={option.id === chosen}
                onClick={() => onChoose(option.id)}
              >
                {optionLabel(option, lang, labels)}
              </button>
            ) : (
              <span className={styles.readOnly}>{optionLabel(option, lang, labels)}</span>
            )}
          </li>
        ))}
      </ul>
      {onChoose && <p className={styles.hint}>{t.discussion.answerHint}</p>}

      {question.answers.length > 0 && (
        <ul className={styles.answers}>
          {question.answers.map((answer) => {
            const option = question.options.find((entry) => entry.id === answer.optionId)
            return (
              <li key={answer.authorId}>
                {answer.authorName || t.discussion.formerParticipant} · {option && optionLabel(option, lang, labels)}
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
