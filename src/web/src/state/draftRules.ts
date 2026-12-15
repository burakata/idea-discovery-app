// Small rules of Burak's queue, as plain code so they can be tested.
import type { AiMode, Draft, ProposalList, Room } from './context'
import { hasDiscussion } from './roomRules'

// Drafts are Burak's alone. Owners never ask for them, never poll them and have no queue,
// whatever the server would answer: the client does not try (the server still refuses).
export function canSeeQueue(viewer: { isConsultant: boolean } | null): boolean {
  return viewer?.isConsultant === true
}

// The list is newest first. Only the newest draft matters: an older one is decided or replaced.
// A draft posted automatically needs nothing from Burak, so it never hides one that waits.
export function newestDraft(drafts: Draft[]): Draft | undefined {
  return drafts.find((draft) => draft.state !== 'published')
}

// The drafts posted automatically, newest first, for the quiet cards under the one that waits.
export function postedDrafts(drafts: Draft[], limit = 3): Draft[] {
  return drafts.filter((draft) => draft.state === 'published').slice(0, limit)
}

// Whether a draft is being written or waits for Burak: what turning the assistant off closes
// (the server closes queued, drafting and ready drafts; a failed or empty one is left).
export function hasOpenDraft(drafts: Draft[]): boolean {
  return drafts.some((draft) => draft.state === 'queued' || draft.state === 'drafting' || draft.state === 'ready')
}

// A consultant's opening question follows the same approval path even in Automatic.
// Until the queue is known, do not offer a second request.
export function firstQuestionAction(mode: AiMode | null, drafts: Draft[] | undefined) {
  if (!mode || mode === 'off' || !drafts) return 'manual'
  return hasOpenDraft(drafts) ? 'review' : 'draft'
}

// What the queue shows for the newest draft.
export type QueueView = 'ready' | 'staleReady' | 'writing' | 'failed' | 'noReply' | 'published' | 'empty'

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
    case 'published':
      return 'published'
    default:
      return 'empty'
  }
}

// How many drafts need Burak: the newest one, when it is ready or failed (so 0 or 1).
export function waitingCount(drafts: Draft[]): number {
  const view = queueView(newestDraft(drafts))
  return view === 'ready' || view === 'staleReady' || view === 'failed' ? 1 : 0
}

// How many things wait for Burak in the queue and on its badge: the draft above, each summary
// suggestion that is ready, and each snapshot or guide draft.
export function waitingTotal(drafts: Draft[], proposals: ProposalList, outputDrafts = 0): number {
  return waitingCount(drafts) + proposals.proposals.length + outputDrafts
}

// Whether the Lead is writing summary suggestions now: the list is read again meanwhile.
export function proposalsWriting(proposals: ProposalList): boolean {
  return proposals.run?.state === 'queued' || proposals.run?.state === 'drafting'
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
