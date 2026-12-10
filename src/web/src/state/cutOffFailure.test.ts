import { describe, expect, it } from 'vitest'
import { toDraft } from '../api/drafts'
import { consultant } from '../strings/consultant'
import { createApiSession } from './apiSession'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const draftRow = {
  id: 'd1',
  conversationNumber: 2,
  state: 'failed',
  text: '',
  originalText: '',
  language: 'en',
  trigger: 'owner_message',
  answersMessageId: 'm1',
  stale: false,
  failureReason: 'max_tokens',
  createdAt: '2026-12-01T10:00:00Z',
}

describe('a reply cut off at the output limit', () => {
  it('keeps max_tokens on a draft and still maps an unknown reason to error', () => {
    expect(toDraft(draftRow)?.failureReason).toBe('max_tokens')
    expect(toDraft({ ...draftRow, failureReason: 'odd' })?.failureReason).toBe('error')
  })

  it('keeps max_tokens on a suggestion run and still maps an unknown reason to error', async () => {
    const read = async (failureReason: string) => {
      const send = (async (input: RequestInfo | URL) => {
        const url = String(input)
        if (url === '/api/auth/csrf') return json({ token: 'T' })
        if (url === '/api/auth/me') return json({ id: 'b', displayName: 'Burak', uiLanguage: 'en', isConsultant: true })
        if (url === '/api/projects') return json([])
        return json({
          run: { id: 'r', state: 'failed', failureReason, conversationNumber: 1, createdAt: '' },
          proposals: [],
        })
      }) as typeof fetch
      const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
      await session.start()
      return (await session.listProposals('p')).run?.failureReason
    }
    expect(await read('max_tokens')).toBe('max_tokens')
    expect(await read('odd')).toBe('error')
  })

  it('has its own line in the queue and in the suggestions', () => {
    expect(consultant.queue.failed.max_tokens).toContain('cut off')
    expect(consultant.proposals.failed.max_tokens).toContain('cut off')
    expect(consultant.queue.failed.max_tokens).not.toBe(consultant.queue.failed.error)
  })
})
