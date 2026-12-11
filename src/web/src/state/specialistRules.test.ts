import { describe, expect, it } from 'vitest'
import type { AgentRun, Draft } from './context'
import { latestRun, sendBlock, suggestedText } from './specialistRules'

const base: AgentRun = {
  id: 'r1',
  role: 'clarity_reviewer',
  askedBy: 'consultant',
  purpose: null,
  conversationNumber: 2,
  state: 'done',
  failureReason: null,
  stale: false,
  context: { firstMessage: 1, lastMessage: 3, leftOut: 0, summaryIncluded: true, instructionsVersion: null },
  result: {
    role: 'clarity_reviewer',
    finding: 'f',
    evidence: [],
    ambiguity: null,
    interviewerIssue: null,
    nextAction: { kind: 'question', text: 'Q?', language: 'en', when: 'now' },
    why: 'w',
    caution: null,
  },
  sources: [],
  createdAt: '',
  updatedAt: '',
}

const draft = (state: Draft['state']) => ({ state }) as Draft
const free = { activeNumber: 2, aiOff: false, drafts: [] as Draft[] }

describe('Send to my queue', () => {
  it('can be pressed when the discussion is active, the AI is on and nothing waits', () => {
    expect(sendBlock(base, free)).toBeNull()
  })

  it('says why not: the discussion finished, the AI is off, a draft waits', () => {
    expect(sendBlock(base, { ...free, activeNumber: null })).toBe('finished')
    expect(sendBlock(base, { ...free, activeNumber: 3 })).toBe('finished')
    expect(sendBlock(base, { ...free, aiOff: true })).toBe('off')
    expect(sendBlock(base, { ...free, drafts: [draft('ready')] })).toBe('draftWaiting')
    expect(sendBlock(base, { ...free, drafts: [draft('approved'), draft('rejected')] })).toBeNull()
  })

  it('offers only owner-facing text', () => {
    expect(suggestedText(base)).toBe('Q?')
    const none = { ...base, result: { ...base.result!, nextAction: { kind: 'none', text: null, language: null, when: 'later' } } } as AgentRun
    expect(suggestedText(none)).toBeNull()
    expect(suggestedText({ ...base, state: 'queued', result: null })).toBeNull()
    const specialist = {
      ...base,
      role: 'domain_specialist',
      result: { role: 'domain_specialist', explanation: 'E.', question: 'Q?', language: 'en' },
    } as AgentRun
    expect(suggestedText(specialist)).toBe('E.\n\nQ?')
  })

  it('takes the newest run of a role', () => {
    const newer = { ...base, id: 'r2' }
    expect(latestRun([newer, base], 'clarity_reviewer')?.id).toBe('r2')
    expect(latestRun([newer, base], 'domain_specialist')).toBeUndefined()
  })
})
