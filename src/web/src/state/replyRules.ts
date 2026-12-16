// The writer's reply box. Storage and message delivery stay outside these decisions.
import { outgoingMessage } from './roomRules'
import type { AnswerChoice, UnsentDraft } from './unsentText'

export interface ReplyDraft extends UnsentDraft {
  number: number | null
  saveFailed?: boolean
}

export const emptyReply: ReplyDraft = { number: null, text: '', choice: null }

// Prefer this conversation's draft. Only plain text can follow the writer to another one.
export function restoreReply(
  number: number,
  current: ReplyDraft,
  saved: UnsentDraft,
  carried: { number: number; text: string } | null,
): ReplyDraft {
  if (current.number === number) return current
  if (saved.text || saved.choice) return { ...saved, number }
  if (!current.choice && current.text.trim()) return current
  return carried ? { ...carried, choice: null } : emptyReply
}

export function toggleAnswer(current: AnswerChoice | null, next: AnswerChoice) {
  return current?.messageId === next.messageId && current.optionId === next.optionId ? null : next
}

// A 409 closes the box immediately, even before the next poll and after discarding an answer.
export function draftStatus(draft: ReplyDraft, number: number, canWrite: boolean, refused: number | null) {
  const here = draft.number === number
  const composerShown = canWrite && refused !== number
  return {
    composerShown,
    choice: here ? draft.choice : null,
    stranded: here && !composerShown && (!!draft.choice || !!draft.text.trim()),
    carried: !here && draft.number !== null && !draft.choice && !!draft.text.trim(),
  }
}

interface ReplyContext {
  composerShown: boolean
  isConsultant: boolean
  off: boolean
  mention: boolean
  sending: boolean
  // Resolved only from the loaded question in the conversation on screen.
  chosenLabel: string | null
}

export function composeReply(draft: UnsentDraft, context: ReplyContext) {
  const { composerShown, isConsultant, off, mention, sending, chosenLabel } = context
  const canAnswer = composerShown && !isConsultant
  const canAsk = canAnswer && !off && !draft.choice
  const asking = canAsk && mention
  // A note must never become a standalone message during loading or a conversation switch.
  const unresolved = !!draft.choice && (!canAnswer || chosenLabel === null)
  const { text, tooLong } = outgoingMessage(draft.text, chosenLabel, asking)
  const canSend = composerShown && !unresolved && !!text && !sending && !tooLong
  return { canAnswer, canAsk, asking, unresolved, outgoing: text, tooLong, canSend }
}
