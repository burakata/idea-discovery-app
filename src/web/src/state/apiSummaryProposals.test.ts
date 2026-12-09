import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { createApiSession } from './apiSession'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const source = {
  messageId: 'm1',
  conversationNumber: 1,
  number: 3,
  authorName: 'Elif',
  authorRole: 'owner',
  authorLeft: false,
  text: 'Bence yemekler bir gün önceden sipariş edilmeli.',
  language: 'tr',
  createdAt: '2026-12-01T10:00:00Z',
  translation: 'I think meals should be ordered a day ahead.',
}

const proposal = {
  id: 'p1',
  state: 'ready',
  action: 'reword',
  group: 'open',
  text: { en: 'Are meals always ordered ahead?', tr: 'Yemekler hep önceden mi sipariş ediliyor?' },
  statementId: 's1',
  statementText: { en: 'Meals are ordered ahead.', tr: 'Yemekler önceden sipariş ediliyor.' },
  stale: true,
  sources: [source],
}

const statement = {
  id: 's1',
  group: 'open',
  text: proposal.text,
  source: 'discussion',
  conversationNumber: 1,
  saidBy: [],
  version: 2,
  confirmedAt: null,
  confirmedByName: null,
  reactions: [],
  sources: [source],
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

describe('the Lead’s summary suggestions against the API', () => {
  it('reads the run and the waiting suggestions, with their sources as written', async () => {
    const run = {
      id: 'r1',
      state: 'done',
      failureReason: null,
      conversationNumber: 1,
      createdAt: '2026-12-01T10:05:00Z',
    }
    const { session, calls } = await signedIn(() => json({ run, proposals: [proposal] }))
    const list = await session.listProposals('p')
    expect(calls).toEqual([
      { url: '/api/consultant/projects/p/summary-proposals', method: 'GET', body: null, csrf: null },
    ])
    expect(list.run).toEqual(run)
    expect(list.proposals).toEqual([
      {
        id: 'p1',
        action: 'reword',
        group: 'open',
        text: proposal.text,
        statementId: 's1',
        statementText: proposal.statementText,
        stale: true,
        sources: [source],
      },
    ])
  })

  it('leaves out a suggestion it cannot show as something Burak can approve', async () => {
    const { session } = await signedIn(() =>
      json({
        run: null,
        proposals: [
          proposal,
          { ...proposal, id: 'p2', action: 'merge' },
          { ...proposal, id: 'p3', group: 'confirmed' },
          { ...proposal, id: 'p4', text: { en: 'Only English.', tr: '' } },
          { ...proposal, id: 'p5', statementText: null },
          { ...proposal, id: '' },
        ],
      }),
    )
    expect((await session.listProposals('p')).proposals.map((entry) => entry.id)).toEqual(['p1'])
  })

  it('asks for a run with the usual CSRF header, and reads a failed run’s reason', async () => {
    const { session, calls } = await signedIn((_url, method) =>
      method === 'POST'
        ? new Response(null, { status: 202 })
        : json({
            run: { id: 'r', state: 'failed', failureReason: 'cap_reached', conversationNumber: 1, createdAt: '' },
            proposals: [],
          }),
    )
    await session.askForProposals('p')
    expect(calls).toEqual([
      { url: '/api/consultant/projects/p/summary-proposals', method: 'POST', body: {}, csrf: 'T' },
    ])
    expect((await session.listProposals('p')).run?.failureReason).toBe('cap_reached')
  })

  it('approves as written with an empty body, or with only what Burak changed', async () => {
    const { session, calls } = await signedIn(() => json(statement))
    const approved = await session.approveProposal('p', 'p1')
    await session.approveProposal('p', 'p1', { group: 'early' })
    await session.approveProposal('p', 'p1', { text: { en: 'A', tr: 'B' } })
    expect(approved.sources?.map((entry) => entry.messageId)).toEqual(['m1'])
    expect(calls.map((c) => [c.url, c.method, c.body, c.csrf])).toEqual([
      ['/api/consultant/projects/p/summary-proposals/p1/approve', 'POST', {}, 'T'],
      ['/api/consultant/projects/p/summary-proposals/p1/approve', 'POST', { group: 'early' }, 'T'],
      ['/api/consultant/projects/p/summary-proposals/p1/approve', 'POST', { text: { en: 'A', tr: 'B' } }, 'T'],
    ])
  })

  it('rejects through its own route', async () => {
    const { session, calls } = await signedIn(() => new Response(null, { status: 204 }))
    await session.rejectProposal('p', 'p1')
    expect(calls.map((c) => [c.url, c.method])).toEqual([
      ['/api/consultant/projects/p/summary-proposals/p1/reject', 'POST'],
    ])
  })

  it('passes each refusal on with the text Burak should read', async () => {
    const keys = async (code: string, status: number) => {
      const { session } = await signedIn(() => json({ error: code }, status))
      const failure = await session.approveProposal('p', 'p1').catch((e: unknown) => e)
      expect(failure).toBeInstanceOf(ApiError)
      return (failure as ApiError).consultantKey
    }
    expect(await keys('not_ready', 409)).toBe('proposalDealtWith')
    expect(await keys('statement_changed', 409)).toBe('proposalStatementChanged')
    expect(await keys('run_in_progress', 409)).toBe('proposalRunInProgress')
    expect(await keys('no_conversation', 409)).toBe('proposalNoConversation')
    expect(await keys('text_too_long', 400)).toBe('summaryTextTooLong')
  })

  it('does not treat a missing suggestion as a missing project', async () => {
    const { session } = await signedIn(() => json({}, 404))
    await session.rejectProposal('p', 'gone').catch(() => {})
    expect(session.getState().notice).toBeNull()
  })

  it('reads sources on a statement for Burak, and none on an owner’s read', async () => {
    const { session } = await signedIn(() =>
      json({ statements: [statement, { ...statement, id: 's2', sources: undefined }] }),
    )
    const [first, second] = await session.loadSummary('p')
    expect(first.sources?.[0].translation).toBe('I think meals should be ordered a day ahead.')
    expect('sources' in second).toBe(false)
  })
})
