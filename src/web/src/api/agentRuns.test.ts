import { describe, expect, it } from 'vitest'
import { toAgentRun, toAgentRuns } from './agentRuns'

const reviewer = {
  finding: 'Two owners differ.',
  evidence: [{ message: 3, point: 'Says a day ahead.' }],
  ambiguity: { kind: 'disagreement', text: 'Not always.' },
  interviewerIssue: null,
  nextAction: { kind: 'question', text: 'Always a day ahead?', language: 'en', when: 'now' },
  why: 'Different answers.',
  caution: null,
}

const run = (change: Record<string, unknown> = {}) => ({
  id: 'r1',
  role: 'clarity_reviewer',
  trigger: 'consultant',
  purpose: null,
  conversation: 1,
  state: 'done',
  failureReason: null,
  stale: false,
  context: { firstMessage: 1, lastMessage: 4, leftOut: 0, summaryIncluded: true, instructionsVersion: 2 },
  result: reviewer,
  sources: [{ number: 3, writer: 'Elif', role: 'owner', text: 'Siparis bir gun once.' }],
  createdAt: '2026-12-10T10:00:00Z',
  updatedAt: '2026-12-10T10:00:10Z',
  ...change,
})

describe('the specialists’ runs from the API', () => {
  it('reads a finished reviewer run with its sources', () => {
    expect(toAgentRun(run())).toMatchObject({
      id: 'r1',
      role: 'clarity_reviewer',
      state: 'done',
      sources: [{ number: 3, writer: 'Elif', role: 'owner' }],
      result: { role: 'clarity_reviewer', nextAction: { kind: 'question', language: 'en', when: 'now' } },
    })
  })

  it('reads a run the assistant asked for itself, keeping its reason as the purpose', () => {
    expect(toAgentRun(run({ trigger: 'lead', purpose: 'find-gaps' }))).toMatchObject({
      askedBy: 'lead',
      purpose: 'find-gaps',
      focus: null,
    })
  })

  it('reads a domain specialist run', () => {
    const read = toAgentRun(
      run({ role: 'domain_specialist', purpose: 'payments', result: { explanation: 'Plain.', question: 'How?', language: 'tr' } }),
    )
    expect(read?.result).toEqual({ role: 'domain_specialist', explanation: 'Plain.', question: 'How?', language: 'tr' })
  })

  it.each([
    ['no id', { id: '' }],
    ['unknown role', { role: 'lead' }],
    ['unknown state', { state: 'paused' }],
    ['unknown trigger', { trigger: 'robot' }],
    ['finished with no result', { result: null }],
    ['unknown action kind', { result: { ...reviewer, nextAction: { ...reviewer.nextAction, kind: 'post' } } }],
    ['unknown ambiguity kind', { result: { ...reviewer, ambiguity: { kind: 'mood', text: 'x' } } }],
    ['unknown language', { result: { ...reviewer, nextAction: { ...reviewer.nextAction, language: 'de' } } }],
  ])('leaves out a run with %s', (_name, change) => {
    expect(toAgentRun(run(change))).toBeNull()
  })

  it('drops a source with an unknown role but keeps the run', () => {
    const read = toAgentRun(run({ sources: [{ number: 3, writer: 'X', role: 'robot', text: 't' }, { number: 4, writer: 'Y', role: 'owner', text: 'u' }] }))
    expect(read?.sources.map((source) => source.number)).toEqual([4])
  })

  it('keeps a text that looks like markup as plain text', () => {
    const read = toAgentRun(run({ result: { ...reviewer, finding: '<b>**bold**</b>' } }))
    expect(read?.result?.role === 'clarity_reviewer' && read.result.finding).toBe('<b>**bold**</b>')
  })

  it('shows an unknown failure reason as a plain error and a failed run has no result', () => {
    expect(toAgentRun(run({ state: 'failed', failureReason: 'weird', result: null }))).toMatchObject({
      state: 'failed',
      failureReason: 'error',
      result: null,
    })
  })

  it('throws for a body that is not a list', () => {
    expect(() => toAgentRuns({})).toThrow()
    expect(toAgentRuns({ runs: [run(), { id: 'x' }] })).toHaveLength(1)
  })
})
