// Small rules of Burak's queue, as plain code so they can be tested.
import type { Draft, Room } from './context'
import { hasDiscussion } from './roomRules'

// Drafts are Burak's alone. Owners never ask for them, never poll them and have no queue,
// whatever the server would answer: the client does not try (the server still refuses).
export function canSeeQueue(viewer: { isConsultant: boolean } | null): boolean {
  return viewer?.isConsultant === true
}

// The list is newest first. Only the newest draft matters: an older one is decided or replaced.
export function newestDraft(drafts: Draft[]): Draft | undefined {
  return drafts[0]
}

// What the queue shows for the newest draft.
export type QueueView = 'ready' | 'staleReady' | 'writing' | 'failed' | 'noReply' | 'empty'

export function queueView(draft: Draft | undefined): QueueView {
  switch (draft?.state) {
    case 'ready':
      return draft.stale ? 'staleReady' : 'ready'
    case 'queued':
    case 'drafting':
      return 'writing'
    case 'failed':
      return 'failed'
    case 'no_reply':
      return 'noReply'
    default:
      return 'empty'
  }
}

// How many drafts need Burak: the newest one, when it is ready or failed (so 0 or 1).
export function waitingCount(drafts: Draft[]): number {
  const view = queueView(newestDraft(drafts))
  return view === 'ready' || view === 'staleReady' || view === 'failed' ? 1 : 0
}

// Whether the room asks for drafts at all: Burak only, and only once the room has a discussion.
// Owners get no feed, so no draft is ever requested for them.
export function draftFeedEnabled(viewer: { isConsultant: boolean } | null, room: Room | null): boolean {
  return canSeeQueue(viewer) && room !== null && hasDiscussion(room)
}

// Whether the discussion offers "Ask the AI assistant": Burak, in the conversation that is active.
// (The controls already say who may finish it; asking follows the same rule.)
export function showsAsk(viewer: { isConsultant: boolean } | null, controls: { canFinish: boolean }): boolean {
  return canSeeQueue(viewer) && controls.canFinish
}

// Reject is offered on a draft that is ready (stale or not) or failed: the API answers 204 for
// these (and for a draft without a reply), and 409 for one still being written or decided.
export function canReject(view: QueueView): boolean {
  return view === 'ready' || view === 'staleReady' || view === 'failed'
}
