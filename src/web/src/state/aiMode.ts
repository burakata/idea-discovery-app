// Small rules of the AI mode, as plain code so they can be tested. The server decides again
// on every call; these only say what the screens offer.
import type { AiMode, ConversationSummary } from './context'

// In the order the switch shows them.
export const AI_MODES: readonly AiMode[] = ['off', 'review', 'automatic']

export const isAiMode = (value: unknown): value is AiMode => AI_MODES.includes(value as AiMode)

// The mode Burak's switch shows: his, for the conversation that is active. Null means no switch
// (an owner, a finished conversation, or a server that did not say).
export function switchMode(
  viewer: { isConsultant: boolean } | null,
  conversation: ConversationSummary | undefined,
): AiMode | null {
  if (viewer?.isConsultant !== true || conversation?.state !== 'active') return null
  return conversation.aiMode ?? null
}

// Whether the assistant is off in this conversation: Burak's list says the mode, an owner's only that
// it is paused. One check for both, so asking, approving, the hint and the assistant's row follow it.
export const isOff = (conversation: ConversationSummary | undefined): boolean =>
  conversation?.aiMode === 'off' || conversation?.aiPaused === true

// Owners get one quiet line above the message box, and only when the assistant is paused and they can write.
export function showsPausedLine(
  viewer: { isConsultant: boolean } | null,
  conversation: ConversationSummary | undefined,
  canWrite: boolean,
): boolean {
  return viewer?.isConsultant === false && canWrite && conversation?.aiPaused === true
}

// Turning the assistant off closes the draft that waits; Burak is asked first only when one does.
export function needsOffConfirm(next: AiMode, current: AiMode, draftWaiting: boolean): boolean {
  return next === 'off' && current !== 'off' && draftWaiting
}
