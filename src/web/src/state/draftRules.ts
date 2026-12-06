// Small rules of Burak's queue, as plain code so they can be tested.
import type { Draft } from './context'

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
