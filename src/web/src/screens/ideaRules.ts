import type { ConversationSummary, RoomMessage, SummaryStatement } from '../state/context'
import { currentReactionOf, ownerCanReact } from './summaryRules'

// Only a published question at the end of the active discussion can invite a reply.
// An older question may have been answered in free text or overtaken by another message.
export function ownerStep(
  userId: string,
  conversation: Pick<ConversationSummary, 'number' | 'state'> | undefined,
  hasDraft: boolean,
  messages: RoomMessage[] | null | undefined,
  summary: SummaryStatement[] | null | undefined,
) {
  const active = conversation?.state === 'active'
  if (active && hasDraft) return { kind: 'resume' } as const
  if (active && messages === undefined) return { kind: 'loading' } as const
  const last = active ? messages?.at(-1) : undefined
  if (
    last && (last.authorRole === 'assistant' || last.authorRole === 'consultant') &&
    (last.question || last.text.trimEnd().endsWith('?')) &&
    !last.question?.answers.some((answer) => answer.authorId === userId)
  ) return { kind: 'question', message: last } as const

  if (summary === undefined) return { kind: 'loading' } as const
  const count = summary?.filter((s) => ownerCanReact(s, false) && !currentReactionOf(s, userId)).length
  if (count) return { kind: 'check', count } as const
  if (!active) {
    if (summary?.length || !conversation) return { kind: 'summary' } as const
    return { kind: 'read' } as const
  }
  if (messages?.length === 0 && conversation.number === 1) return { kind: 'start' } as const
  if (last?.authorId === userId && summary) return { kind: 'caughtUp' } as const
  return { kind: 'continue' } as const
}
