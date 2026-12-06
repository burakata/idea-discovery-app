import { describe, expect, it } from 'vitest'
import type { Draft, DraftState } from './context'
import { canSeeQueue, newestDraft, queueView, waitingCount } from './draftRules'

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
