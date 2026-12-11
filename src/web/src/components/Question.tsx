import { useState } from 'react'
import type { ErrorKey } from '../api/client'
import type { MessageQuestion } from '../state/context'
import { answerText, optionLabel } from '../state/questionRules'
import { MAX_MESSAGE_LENGTH } from '../state/roomRules'
import { useT } from '../strings'
import { Button } from './Button'
import { NoticeBox } from './Card'
import { TextArea } from './Field'
import styles from './Question.module.css'

interface Props {
  question: MessageQuestion
  // Left out when this person cannot answer: the options are then read only.
  onAnswer?: (optionId: string, text: string) => Promise<ErrorKey | null>
}

// The options beneath one of the assistant's questions, and who answered what, by name.
export function Question({ question, onAnswer }: Props) {
  const { t, lang } = useT()
  const [chosen, setChosen] = useState<string | null>(null)
  const [note, setNote] = useState('')
  const [sending, setSending] = useState(false)
  const [problem, setProblem] = useState<ErrorKey | null>(null)
  const labels = { somethingElse: t.discussion.somethingElse, notDecided: t.discussion.notDecided }
  const selected = question.options.find((option) => option.id === chosen)
  const label = selected ? optionLabel(selected, lang, labels) : ''

  const send = async () => {
    if (!onAnswer || !selected || sending) return
    setSending(true)
    setProblem(null)
    const failed = await onAnswer(selected.id, answerText(label, note))
    setSending(false)
    if (failed) setProblem(failed)
    else {
      setChosen(null)
      setNote('')
    }
  }

  return (
    <div className={styles.question}>
      <ul className={styles.options} aria-label={t.discussion.answerOptions}>
        {question.options.map((option) => (
          <li key={option.id}>
            {onAnswer ? (
              <button
                type="button"
                className={styles.option}
                aria-pressed={option.id === chosen}
                onClick={() => {
                  setChosen(option.id === chosen ? null : option.id)
                  setProblem(null)
                }}
              >
                {optionLabel(option, lang, labels)}
              </button>
            ) : (
              <span className={styles.readOnly}>{optionLabel(option, lang, labels)}</span>
            )}
          </li>
        ))}
      </ul>
      {onAnswer && <p className={styles.hint}>{t.discussion.answerHint}</p>}

      {onAnswer && selected && (
        <div className={styles.reply}>
          <TextArea
            value={note}
            onChange={(event) => setNote(event.target.value)}
            aria-label={t.discussion.answerNoteLabel}
            placeholder={t.discussion.answerNoteLabel}
            maxLength={MAX_MESSAGE_LENGTH - label.length - 1}
          />
          <Button variant="primary" icon="send" disabled={sending} onClick={() => void send()}>
            {t.discussion.send}
          </Button>
        </div>
      )}
      {onAnswer && problem && (
        <div role="alert">
          <NoticeBox tone="amber">{t.errors[problem]}</NoticeBox>
        </div>
      )}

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
