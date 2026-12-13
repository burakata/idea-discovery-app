import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { createApiSession } from './apiSession'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const statement = {
  id: 's1',
  group: 'early',
  text: { en: 'A', tr: 'B' },
  source: 'discussion',
  conversationNumber: 1,
  saidBy: [],
  version: 1,
  confirmedAt: null,
  confirmedByName: null,
  reactions: [],
}

async function signedIn(answer: (url: string, method: string) => Response | undefined) {
  const calls: { url: string; method: string; body: unknown; csrf: string | null }[] = []
  const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    const method = init?.method ?? 'GET'
    if (url === '/api/auth/csrf') return json({ token: 'T' })
    if (url === '/api/auth/me') return json({ id: 'b', displayName: 'Burak', uiLanguage: 'en', isConsultant: true })
    if (url === '/api/projects') return json([])
    const headers = (init?.headers ?? {}) as Record<string, string>
    calls.push({
      url,
      method,
      body: typeof init?.body === 'string' ? JSON.parse(init.body) : null,
      csrf: headers['X-CSRF-TOKEN'] ?? null,
    })
    return answer(url, method) ?? json({}, 404)
  }) as typeof fetch
  const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
  await session.start()
  return { session, calls }
}

describe('the shared summary against the API', () => {
  it('reads the project’s statements', async () => {
    const { session, calls } = await signedIn(() => json({ statements: [statement] }))
    expect((await session.loadSummary('p1')).map((s) => s.id)).toEqual(['s1'])
    expect(calls).toEqual([{ url: '/api/projects/p1/summary', method: 'GET', body: null, csrf: null }])
  })

  it('sends an owner’s answer, with a correction for "not right" only when there is one', async () => {
    const { session, calls } = await signedIn(() => json(statement))
    await session.reactToStatement('p1', 's1', 2, 'right')
    await session.reactToStatement('p1', 's1', 2, 'notRight', 'Not always.')
    await session.reactToStatement('p1', 's1', 2, 'notRight')
    expect(calls.map((c) => [c.url, c.method, c.body, c.csrf])).toEqual([
      ['/api/projects/p1/summary/s1/reaction', 'POST', { version: 2, kind: 'right' }, 'T'],
      ['/api/projects/p1/summary/s1/reaction', 'POST', { version: 2, kind: 'notRight', correction: 'Not always.' }, 'T'],
      ['/api/projects/p1/summary/s1/reaction', 'POST', { version: 2, kind: 'notRight' }, 'T'],
    ])
  })

  it('takes an answer back through its own route', async () => {
    const { session, calls } = await signedIn(() => json(statement))
    await session.clearReaction('p1', 's1', 2)
    expect(calls.map((c) => [c.url, c.method, c.body])).toEqual([['/api/projects/p1/summary/s1/reaction/remove', 'POST', { version: 2 }]])
  })

  it('adds with both texts, the group, the source and who said it', async () => {
    const { session, calls } = await signedIn(() => json(statement, 201))
    await session.addStatement('p1', { text: { en: 'A', tr: 'B' }, group: 'open', source: 'onPaper', saidBy: ['u1'] })
    expect(calls).toEqual([
      {
        url: '/api/consultant/projects/p1/summary',
        method: 'POST',
        body: { text: { en: 'A', tr: 'B' }, group: 'open', source: 'onPaper', saidBy: ['u1'] },
        csrf: 'T',
      },
    ])
  })

  it('confirms, edits and removes through Burak’s routes; an edit of a confirmed statement has no group', async () => {
    const { session, calls } = await signedIn((url) =>
      url.endsWith('/remove') ? new Response(null, { status: 204 }) : json(statement),
    )
    await session.confirmStatement('p1', 's1')
    await session.editStatement('p1', 's1', { text: { en: 'A', tr: 'B' }, source: 'discussion' })
    await session.removeStatement('p1', 's1')
    expect(calls.map((c) => [c.url, c.method, c.body])).toEqual([
      ['/api/consultant/projects/p1/summary/s1/confirm', 'POST', {}],
      ['/api/consultant/projects/p1/summary/s1/edit', 'POST', { text: { en: 'A', tr: 'B' }, source: 'discussion' }],
      ['/api/consultant/projects/p1/summary/s1/remove', 'POST', {}],
    ])
  })

  it('passes a refusal on as an ApiError with its code, for the screen to show as text', async () => {
    const { session } = await signedIn(() => json({ error: 'not_early' }, 409))
    const failure = await session.reactToStatement('p1', 's1', 2, 'right').catch((e: unknown) => e)
    expect(failure).toBeInstanceOf(ApiError)
    expect([(failure as ApiError).status, (failure as ApiError).key]).toEqual([409, 'summaryChanged'])
    const burak = await session.confirmStatement('p1', 's1').catch((e: unknown) => e)
    expect((burak as ApiError).consultantKey).toBe('summaryNotEarly')
  })

  it('does not treat a missing statement as a missing project (the person stays where they are)', async () => {
    const { session } = await signedIn(() => json({}, 404))
    await session.confirmStatement('p1', 'gone').catch(() => {})
    expect(session.getState().notice).toBeNull()
    expect(session.getState().status).toBe('signedIn')
  })

  it('refuses an answer that is not a statement', async () => {
    const { session } = await signedIn(() => json({ id: '' }))
    const failure = await session.confirmStatement('p1', 's1').catch((e: unknown) => e)
    expect((failure as ApiError).status).toBe(502)
  })
})
