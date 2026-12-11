import { describe, expect, it } from 'vitest'
import { toDraft } from './drafts'

const row = { id: 'd1', state: 'ready', text: 'A question?', language: 'en', trigger: 'owner_message' }

describe('a draft from the API', () => {
  it('carries the specialist the assistant consulted', () => {
    expect(toDraft({ ...row, consultRunId: 'r1', consultRole: 'clarity_reviewer' })?.consult).toEqual({
      runId: 'r1',
      role: 'clarity_reviewer',
    })
  })

  it('has no consult without a run id and a known role', () => {
    expect(toDraft(row)?.consult).toBeUndefined()
    expect(toDraft({ ...row, consultRunId: 'r1', consultRole: 'robot' })?.consult).toBeUndefined()
    expect(toDraft({ ...row, consultRunId: null, consultRole: null })?.consult).toBeUndefined()
  })
})
