import { describe, expect, it } from 'vitest'
import type { Draft, DraftState, Room } from './context'
import { canReject, canSeeQueue, draftFeedEnabled, firstQuestionAction, newestDraft, queueView, showsAsk, waitingCount } from './draftRules'

const draft = (state: DraftState, change: Partial<Draft> = {}): Draft => ({
  id: `d-${state}`,
  conversationNumber: 1,
  state,
  text: 'A question?',
  language: 'en',
  trigger: 'owner_message',
  answersMessageId: 'm1',
  stale: false,
  failureReason: state === 'failed' ? 'timeout' : null,
  translation: null,
  createdAt: '2026-12-01T10:00:00Z',
  ...change,
})

describe('who has a queue', () => {
  it('is Burak alone: an owner, or nobody signed in, asks for no draft', () => {
    expect(canSeeQueue({ isConsultant: true })).toBe(true)
    expect(canSeeQueue({ isConsultant: false })).toBe(false)
    expect(canSeeQueue(null)).toBe(false)
  })
})

describe('the consultant’s first question', () => {
  it('offers only manual writing when off or while the mode or queue is unknown', () => {
    expect(firstQuestionAction(null, [])).toBe('manual')
    expect(firstQuestionAction('off', [draft('ready')])).toBe('manual')
    expect(firstQuestionAction('review', undefined)).toBe('manual')
  })

  it.each(['review', 'automatic'] as const)('uses the queue in %s and never asks twice', (mode) => {
    expect(firstQuestionAction(mode, [])).toBe('draft')
    expect(firstQuestionAction(mode, [draft('rejected')])).toBe('draft')
    for (const state of ['queued', 'drafting', 'ready'] as const) {
      expect(firstQuestionAction(mode, [draft(state)])).toBe('review')
    }
  })
})

describe('the count on the queue’s badge', () => {
  it('counts the newest draft when it is ready, stale or failed', () => {
    expect(waitingCount([draft('ready')])).toBe(1)
    expect(waitingCount([draft('ready', { stale: true })])).toBe(1)
    expect(waitingCount([draft('failed')])).toBe(1)
  })

  it('counts nothing while a draft is being written, has no reply, or is decided', () => {
    for (const state of ['queued', 'drafting', 'no_reply', 'approved', 'rejected', 'closed'] as const) {
      expect(waitingCount([draft(state)])).toBe(0)
    }
    expect(waitingCount([])).toBe(0)
  })

  it('looks at the newest draft only, so an older ready one does not count', () => {
    expect(waitingCount([draft('approved'), draft('ready', { id: 'old' })])).toBe(0)
    expect(newestDraft([draft('failed'), draft('ready', { id: 'old' })])?.state).toBe('failed')
  })
})

describe('what the queue shows for the newest draft', () => {
  it('has a view for each state', () => {
    expect(queueView(draft('ready'))).toBe('ready')
    expect(queueView(draft('ready', { stale: true }))).toBe('staleReady')
    expect(queueView(draft('queued'))).toBe('writing')
    expect(queueView(draft('drafting'))).toBe('writing')
    expect(queueView(draft('failed'))).toBe('failed')
    expect(queueView(draft('no_reply'))).toBe('noReply')
    expect(queueView(draft('approved'))).toBe('empty')
    expect(queueView(draft('rejected'))).toBe('empty')
    expect(queueView(draft('closed'))).toBe('empty')
    expect(queueView(undefined)).toBe('empty')
  })

  it('shows a stale flag only on a ready draft', () => {
    expect(queueView(draft('failed', { stale: true }))).toBe('failed')
  })
})

describe('the draft feed and the Ask button', () => {
  const room = { conversations: [{ number: 1 }] } as Room
  const empty = { conversations: [] } as unknown as Room
  const burak = { isConsultant: true }
  const owner = { isConsultant: false }

  it('runs the feed for Burak in a room with a discussion, and for nobody else', () => {
    expect(draftFeedEnabled(burak, room)).toBe(true)
    expect(draftFeedEnabled(owner, room)).toBe(false)
    expect(draftFeedEnabled(null, room)).toBe(false)
    expect(draftFeedEnabled(burak, empty)).toBe(false)
    expect(draftFeedEnabled(burak, null)).toBe(false)
  })

  it('keeps output drafts available in the idea editor before a discussion, for the consultant alone', () => {
    expect(draftFeedEnabled(burak, empty, true)).toBe(true)
    expect(draftFeedEnabled(burak, null, true)).toBe(false)
    expect(draftFeedEnabled(owner, empty, true)).toBe(false)
    expect(draftFeedEnabled(owner, room, true)).toBe(false)
    expect(draftFeedEnabled(null, room, true)).toBe(false)
  })

  it('shows Ask to Burak where he can finish the conversation, never to an owner', () => {
    expect(showsAsk(burak, { canFinish: true })).toBe(true)
    expect(showsAsk(burak, { canFinish: false })).toBe(false)
    expect(showsAsk(owner, { canFinish: true })).toBe(false)
    expect(showsAsk(null, { canFinish: true })).toBe(false)
  })
})

describe('where Reject is offered', () => {
  it('is on ready, stale and failed drafts, where the API accepts it', () => {
    expect(canReject(queueView(draft('ready')))).toBe(true)
    expect(canReject(queueView(draft('ready', { stale: true })))).toBe(true)
    expect(canReject(queueView(draft('failed')))).toBe(true)
  })

  it('is not on a draft being written, without a reply, or already decided', () => {
    expect(canReject(queueView(draft('drafting')))).toBe(false)
    expect(canReject(queueView(draft('no_reply')))).toBe(false)
    expect(canReject(queueView(undefined))).toBe(false)
  })
})
