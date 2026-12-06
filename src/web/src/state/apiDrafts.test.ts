import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { toDraft, toDrafts } from '../api/drafts'
import { toMessage } from '../api/room'
import { consultant } from '../strings/consultant'
import { createApiSession } from './apiSession'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const row = {
  id: 'd1',
  conversationNumber: 2,
  state: 'ready',
  text: 'What happens next?',
  originalText: 'What happens next?',
  language: 'en',
  trigger: 'owner_message',
  answersMessageId: 'm1',
  stale: false,
  failureReason: null,
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-01T10:00:05Z',
}

describe('drafts from the API are checked where they come in', () => {
  it('maps a ready draft', () => {
    expect(toDraft(row)).toEqual({
      id: 'd1',
      conversationNumber: 2,
      state: 'ready',
      text: 'What happens next?',
      language: 'en',
      trigger: 'owner_message',
      answersMessageId: 'm1',
      stale: false,
      failureReason: null,
      translation: null,
      createdAt: '2026-12-01T10:00:00Z',
    })
  })

  it('leaves out a row with no id, or a state this client does not know, so it is never approvable', () => {
    expect(toDraft({ ...row, id: '' })).toBeNull()
    expect(toDraft({ ...row, state: 'sent' })).toBeNull()
    expect(toDraft(null)).toBeNull()
    expect(toDrafts({})).toEqual([])
    expect(toDrafts([row, { ...row, id: 'd2', state: 'nope' }])).toHaveLength(1)
  })

  it('keeps the failure reason only on a failed draft, and shows an unknown reason as an error', () => {
    expect(toDraft({ ...row, state: 'failed', failureReason: 'timeout' })?.failureReason).toBe('timeout')
    expect(toDraft({ ...row, state: 'failed', failureReason: 'odd' })?.failureReason).toBe('error')
    expect(toDraft({ ...row, failureReason: 'timeout' })?.failureReason).toBeNull()
  })

  it('reads a draft Burak asked for, with no message it answers', () => {
    expect(toDraft({ ...row, trigger: 'consultant', answersMessageId: null })).toMatchObject({
      trigger: 'consultant',
      answersMessageId: null,
    })
  })
})

describe('the AI assistant’s messages from the API', () => {
  const assistant = {
    id: 'm9',
    authorKind: 'assistant',
    authorId: null,
    authorName: null,
    authorRole: null,
    authorLeft: false,
    text: 'What happens next?',
    language: 'en',
    translation: null,
    createdAt: '2026-12-01T10:05:00Z',
  }

  it('maps them to the assistant, and does not drop them', () => {
    expect(toMessage(assistant)).toEqual({
      id: 'm9',
      authorId: 'assistant',
      authorName: '',
      authorRole: 'assistant',
      authorLeft: false,
      text: 'What happens next?',
      language: 'en',
      translation: null,
      createdAt: '2026-12-01T10:05:00Z',
    })
  })

  it('still leaves out a person’s row with no writer, and never gives a person the assistant’s role', () => {
    expect(toMessage({ ...assistant, authorKind: 'person' })).toBeNull()
    expect(toMessage({ ...assistant, authorKind: 'user', authorId: 'u1', authorRole: 'assistant' })?.authorRole).toBeNull()
  })
})

async function signedIn(answer: (url: string, method: string) => Response | undefined) {
  const calls: { url: string; method: string; body: string | null }[] = []
  const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    const method = init?.method ?? 'GET'
    if (url === '/api/auth/csrf') return json({ token: 'T' })
    if (url === '/api/auth/me') return json({ id: 'b', displayName: 'Burak', uiLanguage: 'en', isConsultant: true })
    if (url === '/api/projects') return json([])
    calls.push({ url, method, body: typeof init?.body === 'string' ? init.body : null })
    return answer(url, method) ?? json({}, 404)
  }) as typeof fetch
  const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
  await session.start()
  return { session, calls }
}

describe('the drafts against the API', () => {
  it('lists the project’s drafts from Burak’s route, newest first as given', async () => {
    const { session, calls } = await signedIn(() => json([row, { ...row, id: 'd0', state: 'approved' }]))
    const drafts = await session.listDrafts('p1')
    expect(drafts.map((draft) => draft.id)).toEqual(['d1', 'd0'])
    expect(calls).toEqual([{ url: '/api/consultant/projects/p1/drafts', method: 'GET', body: null }])
  })

  it('asks for a draft in the named conversation', async () => {
    const { session, calls } = await signedIn(() => json({ ...row, state: 'queued' }, 202))
    await session.askLead('p1', 3)
    expect(calls).toEqual([{ url: '/api/consultant/projects/p1/conversations/3/lead', method: 'POST', body: '{}' }])
  })

  it('approves as written with an empty body, and with Burak’s edit as `text`', async () => {
    const { session, calls } = await signedIn(() => json({ id: 'm9' }, 201))
    await session.approveDraft('p1', 'd1')
    await session.approveDraft('p1', 'd1', 'A better question?')
    expect(calls.map((call) => [call.url, call.method, JSON.parse(call.body ?? 'null')])).toEqual([
      ['/api/consultant/projects/p1/drafts/d1/approve', 'POST', {}],
      ['/api/consultant/projects/p1/drafts/d1/approve', 'POST', { text: 'A better question?' }],
    ])
  })

  it('rejects and redrafts through their own routes', async () => {
    const { session, calls } = await signedIn((url) =>
      url.endsWith('/reject') ? new Response(null, { status: 204 }) : json({ ...row, state: 'queued' }, 202),
    )
    await session.rejectDraft('p1', 'd1')
    await session.redraftDraft('p1', 'd1')
    expect(calls.map((call) => `${call.method} ${call.url}`)).toEqual([
      'POST /api/consultant/projects/p1/drafts/d1/reject',
      'POST /api/consultant/projects/p1/drafts/d1/redraft',
    ])
  })

  it('says each refusal in its own plain line, and none as the general one', async () => {
    const cases: [string, string][] = [
      ['draft_open', 'A draft is already waiting in your queue.'],
      ['lead_unavailable', 'The AI assistant isn’t set up on this server.'],
      ['conversation_not_active', consultant.errors.conversationNotActive],
      ['draft_not_ready', 'This draft has already been dealt with.'],
      ['draft_not_open', 'This draft has already been dealt with.'],
      ['draft_not_redraftable', 'This draft has already been dealt with.'],
    ]
    for (const [code, line] of cases) {
      const { session } = await signedIn(() => json({ error: code }, 409))
      let failure: unknown
      try {
        await session.approveDraft('p1', 'd1')
      } catch (error) {
        failure = error
      }
      expect(failure).toBeInstanceOf(ApiError)
      const key = (failure as ApiError).consultantKey
      expect(key).not.toBe('generic')
      expect(consultant.errors[key]).toBe(line)
    }
  })
})
