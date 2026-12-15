import { describe, expect, it } from 'vitest'
import { createApiSession } from './apiSession'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const both = (en: string) => ({ en, tr: en + ' (tr)' })
const statement = (id: string, group: string, en: string) => ({ id, group, version: 1, text: both(en), source: 'discussion' })

// A fake server for one project; `seen` collects the calls so a test can look at what was sent.
async function signedIn(seen: Array<{ method: string; url: string; body: unknown }> = [], reads: string[] = []) {
  const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    const method = init?.method ?? 'GET'
    if (method === 'GET') reads.push(url)
    if (method !== 'GET') seen.push({ method, url, body: init?.body ? JSON.parse(String(init.body)) : null })
    if (url === '/api/auth/csrf') return json({ token: 'T' })
    if (url === '/api/auth/me') return json({ id: 'u1', displayName: 'Burak', uiLanguage: 'en', isConsultant: true })
    if (url === '/api/projects') return json([])
    if (url === '/api/projects/p1') {
      return json({ id: 'p1', titleEn: 'T', titleTr: 'T', introEn: 'I', introTr: 'I', members: [] })
    }
    if (url === '/api/projects/p1/conversations') return json([])
    if (url === '/api/projects/p1/idea') {
      return json({
        jobFlow: { steps: [{ who: both('Cook'), what: both('Cooks'), unknown: false, icon: 'people' }] },
        similarBusinesses: { cards: [{ label: both('Box'), how: both('Sells boxes'), url: 'https://example.com' }] },
      })
    }
    if (url === '/api/projects/p1/summary') {
      return json({
        statements: [
          statement('a', 'open', 'How is payment taken?'),
          statement('b', 'early', 'Cooks decide.'),
          statement('c', 'confirmed', 'Neighbours order.'),
          statement('d', 'open', 'Who delivers?'),
        ],
      })
    }
    if (url === '/api/consultant/projects/p1/outputs/job-flow') {
      return json({ current: { number: 2, content: { steps: [] }, createdAt: '2026-12-10T10:00:00Z' } })
    }
    return json({}, 404)
  }) as typeof fetch
  const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
  await session.start()
  return session
}

describe('the idea page’s own read from the API', () => {
  it('fills the job flow and similar businesses from /idea', async () => {
    const room = await (await signedIn()).loadIdea('p1')
    expect(room.jobFlow.map((step) => step.who)).toEqual([both('Cook')])
    expect(room.similarBusinesses).toEqual([{ name: both('Box'), how: both('Sells boxes'), url: 'https://example.com' }])
  })

  it('takes "still unclear" from the summary’s open statements only', async () => {
    const room = await (await signedIn()).loadIdea('p1')
    expect(room.openQuestions).toEqual([both('How is payment taken?'), both('Who delivers?')])
  })

  it('reuses the supplied summary for open questions and print availability, even when empty', async () => {
    const reads: string[] = []
    const session = await signedIn([], reads)
    const summary = await session.loadSummary('p1')
    reads.length = 0
    const content = await session.loadIdea('p1', summary.filter((row) => row.id === 'a'))
    expect(content.openQuestions).toEqual([both('How is payment taken?')])
    expect(content.hasStatements).toBe(true)
    const empty = await session.loadIdea('p1', [])
    expect(empty.openQuestions).toEqual([])
    expect(empty.hasStatements).toBe(false)
    expect(reads).toEqual(['/api/projects/p1/idea', '/api/projects/p1/idea'])
  })
})

describe('the room itself', () => {
  it('does not read the idea page or the summary', async () => {
    const session = await signedIn()
    const room = await session.loadRoom('p1')
    expect(room.content.jobFlow).toEqual([])
    expect(room.content.openQuestions).toEqual([])
  })
})

describe('Burak’s calls for the idea page', () => {
  it('reads the latest version and saves to the kind’s route', async () => {
    const seen: Array<{ method: string; url: string; body: unknown }> = []
    const session = await signedIn(seen)
    expect((await session.getOutput('p1', 'jobFlow'))?.number).toBe(2)
    const content = { steps: [] }
    await expect(session.saveOutput('p1', 'jobFlow', content)).resolves.toMatchObject({ number: 2 })
    expect(seen).toEqual([{ method: 'PUT', url: '/api/consultant/projects/p1/outputs/job-flow', body: content }])
  })
})
