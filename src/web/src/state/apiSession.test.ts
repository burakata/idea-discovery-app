import { describe, expect, it } from 'vitest'
import { createApiSession } from './apiSession'

type Handler = (url: string, method: string) => Response | Error

// A fake server: every call goes to the handler, which answers by method and path.
function session(handler: Handler, extra: { storage?: Record<string, string>; languages?: string[] } = {}) {
  const calls: string[] = []
  const store = extra.storage ?? {}
  const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    calls.push(`${method} ${String(input)}`)
    if (String(input) === '/api/auth/csrf') return json({ token: 'T' })
    const answer = handler(String(input), method)
    if (answer instanceof Error) throw answer
    return answer
  }) as typeof fetch
  const created = createApiSession({
    fetch: send,
    storage: { getItem: (key) => store[key] ?? null, setItem: (key, value) => void (store[key] = value) },
    browserLanguages: extra.languages,
  })
  return { ...created, calls }
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const empty = (status: number) => new Response(null, { status })
const owner = { id: 'u1', displayName: 'Elif Yıldız', uiLanguage: 'tr', isConsultant: false }

describe('sign-in in this browser', () => {
  const email = 'elif@example.test'
  const path = '/projects/fe57dffd-12de-47a8-8cc7-a1a7b9987c7d/summary'
  const other = { ...owner, id: 'u2', displayName: 'Ayşe' }

  it('sends only an ordinary room path and submits a code with leading zeroes without storing it', async () => {
    const requests: unknown[] = []
    const events: unknown[][] = []
    const saved: Record<string, string> = {}
    const s = createApiSession({
      announceChange: (...args) => events.push(args),
      storage: { getItem: () => null, setItem: (key, value) => void (saved[key] = value) },
      fetch: async (input, init) => {
        if (input === '/api/auth/csrf') return json({ token: 'csrf' })
        if (input === '/api/projects') return json([])
        requests.push([input, JSON.parse(String(init?.body)), new Headers(init?.headers).get('X-Expected-User')])
        if (input === '/api/auth/redeem') return json(owner)
        return empty(202)
      },
    })
    await s.requestLink(email, '//somewhere.example')
    await s.requestLink(email, path)
    await s.redeem({ email, code: '001234' }, null)
    expect(requests).toEqual([
      ['/api/auth/request-link', { email }, 'guest'],
      ['/api/auth/request-link', { email, destination: path }, 'guest'],
      ['/api/auth/redeem', { email, code: '001234' }, 'guest'],
    ])
    expect(s.getState().me?.id).toBe(owner.id)
    expect(events).toEqual([[]])
    expect(Object.values(saved)).toEqual(['tr'])
    await s.signOut()
    expect(events).toEqual([[], []])
  })

  it('keeps the current account and projects when the link or code is refused', async () => {
    const s = session((url) => {
      if (url === '/api/auth/me') return json(owner)
      if (url === '/api/auth/redeem') return json({ error: 'link_not_valid' }, 400)
      return json([{ id: 'p1', titleEn: 'Shop' }])
    })
    await s.start()
    for (const credential of ['used-link', { email, code: '000000' }]) {
      await expect(s.redeem(credential, null)).rejects.toMatchObject({ code: 'link_not_valid' })
      expect(s.getState().me?.id).toBe(owner.id)
      expect(s.getState().projects?.[0].id).toBe('p1')
    }
    expect(s.calls).not.toContain('POST /api/auth/sign-out')
  })

  it('announces a successful claim', async () => {
    let changes = 0
    const s = createApiSession({
      announceChange: () => { changes++ },
      fetch: async input => {
        if (input === '/api/auth/csrf') return json({ token: 'csrf' })
        if (input === '/api/join/claim') return json({ ...owner, uiLanguage: 'en' })
        return json([])
      },
    })
    await s.joinContinue()
    expect(changes).toBe(1)
  })

  it('switches to the other account on a signal and rechecks on focus after a missed sign-out', async () => {
    let current: typeof owner | null = owner
    const s = session(url => {
      if (!current) return empty(401)
      return url === '/api/auth/me' ? json(current) : json([{ id: current.id, titleEn: 'Title' }])
    })
    await s.start()
    current = other
    await s.sessionChanged()
    expect(s.getState().me?.id).toBe(other.id)
    expect(s.getState().projects?.[0].id).toBe(other.id)
    current = null
    await s.checkSession()
    expect(s.getState()).toMatchObject({ me: null, projects: null, status: 'signedOut' })
  })

  it('leaves the page alone on a signal or focus when the account is the same', async () => {
    const s = session(url => (url === '/api/auth/me' ? json(owner) : json([{ id: 'p1', titleEn: 'Shop' }])))
    await s.start()
    const before = s.getState()
    let changes = 0
    s.subscribe(() => changes++)
    s.calls.length = 0
    await s.sessionChanged()
    // Focus, pageshow and visibilitychange together ask only once.
    await Promise.all([s.checkSession(), s.checkSession(), s.checkSession()])
    expect(changes).toBe(0)
    expect(s.getState()).toBe(before)
    expect(s.calls).toEqual(['GET /api/auth/me', 'GET /api/auth/me'])
  })

  it('says the person was signed out when the server reports a changed session and then nobody', async () => {
    let ended = false
    const s = session(url => {
      if (ended) return url === '/api/auth/me' ? empty(401) : json({ error: 'session_changed' }, 409)
      return url === '/api/auth/me' ? json(owner) : json([])
    })
    await s.start()
    ended = true
    await s.loadProjects()
    await expect.poll(() => s.getState().status).toBe('signedOut')
    expect(s.getState()).toMatchObject({ me: null, projects: null, notice: 'signedOut' })
  })

  it('recovers from a missed signal when a read would use a different identity', async () => {
    let current = owner
    const reads: unknown[] = []
    const s = createApiSession({
      fetch: async (input, init) => {
        const expected = new Headers(init?.headers).get('X-Expected-User')
        reads.push([input, expected])
        if (input === '/api/auth/me') return json(current)
        if (expected !== current.id) return json({ error: 'session_changed' }, 409)
        return json([{ id: current.id, titleEn: 'Title' }])
      },
    })
    await s.start()
    current = other
    await s.loadProjects()
    await expect.poll(() => s.getState().projects?.[0].id).toBe(other.id)
    expect(reads).toEqual([
      ['/api/auth/me', null], ['/api/projects', owner.id], ['/api/projects', owner.id],
      ['/api/auth/me', null], ['/api/projects', other.id],
    ])
  })
})

describe('a 401 on the project list', () => {
  it('signs the person out and keeps the "signed out" notice', async () => {
    const s = session((url) => (url === '/api/auth/me' ? json(owner) : json({}, 401)))
    await s.start()
    const state = s.getState()
    expect(state.status).toBe('signedOut')
    expect(state.me).toBeNull()
    expect(state.projects).toBeNull()
    expect(state.notice).toBe('signedOut')
  })

  it('survives other changes, such as the visitor switching language', async () => {
    const s = session((url) => (url === '/api/auth/me' ? json(owner) : json({}, 401)))
    await s.start()
    expect(s.getState().notice).toBe('signedOut')
    s.setLanguage('en')
    expect(s.getState().notice).toBe('signedOut')
  })

  it('is cleared by the sign-in itself, before any project reload could clear it', async () => {
    let listAnswers: Response = json({}, 401)
    const s = session((url) => {
      if (url === '/api/auth/me' || url === '/api/auth/redeem') return json(owner)
      return listAnswers
    })
    await s.start()
    expect(s.getState().status).toBe('signedOut')
    expect(s.getState().notice).toBe('signedOut')

    // The first change redeem announces must already have the notice gone.
    const seen: Array<string | null> = []
    s.subscribe(() => seen.push(s.getState().notice))
    listAnswers = json([])
    await s.redeem('a-token', null)
    expect(seen[0]).toBeNull()
    expect(s.getState().status).toBe('signedIn')
  })
})

describe('a project list that fails to load', () => {
  it('reports the error and does not pretend the list is empty', async () => {
    const s = session((url) => (url === '/api/auth/me' ? json(owner) : json({}, 500)))
    await s.start()
    const state = s.getState()
    expect(state.status).toBe('signedIn')
    expect(state.projects).toBeNull()
    expect(state.projectsError).toBe('generic')
  })

  it('reports a lost connection as the network error', async () => {
    const s = session((url) => (url === '/api/auth/me' ? json(owner) : new TypeError('offline')))
    await s.start()
    expect(s.getState().projectsError).toBe('network')
  })

  it('shows the projects when they load', async () => {
    const s = session((url) =>
      url === '/api/auth/me' ? json(owner) : json([{ id: 'p1', titleEn: 'Shop', titleTr: 'Dükkan' }]),
    )
    await s.start()
    expect(s.getState().projects).toEqual([{ id: 'p1', title: { en: 'Shop', tr: 'Dükkan' } }])
    expect(s.getState().projectsError).toBeNull()
  })
})

describe('signing out', () => {
  const signedIn = (signOut: () => Response | Error) =>
    session((url) => {
      if (url === '/api/auth/me') return json(owner)
      if (url === '/api/auth/sign-out') return signOut()
      return json([])
    })

  it('clears the session when the server answers 204, and says the person signed out', async () => {
    const s = signedIn(() => empty(204))
    await s.start()
    await s.signOut()
    expect(s.getState().status).toBe('signedOut')
    expect(s.getState().notice).toBe('signedOutByYou')
  })

  it('clears the session when the server says nobody is signed in (401)', async () => {
    const s = signedIn(() => json({}, 401))
    await s.start()
    await s.signOut()
    expect(s.getState().status).toBe('signedOut')
    expect(s.getState().notice).toBe('signedOutByYou')
  })

  it('stays signed in and shows the error when the server fails', async () => {
    const s = signedIn(() => json({}, 500))
    await s.start()
    await s.signOut()
    expect(s.getState().status).toBe('signedIn')
    expect(s.getState().me).not.toBeNull()
    expect(s.getState().actionError).toBe('generic')
  })

  it('stays signed in and shows the network error when there is no connection', async () => {
    const s = signedIn(() => new TypeError('offline'))
    await s.start()
    await s.signOut()
    expect(s.getState().status).toBe('signedIn')
    expect(s.getState().actionError).toBe('network')
  })
})

describe('the language before sign-in', () => {
  const nobody: Handler = () => json({}, 401)

  it('uses a supported browser language when nothing is saved', () => {
    expect(session(nobody, { languages: ['tr-TR', 'en'] }).getState().guestLanguage).toBe('tr')
  })

  it('falls back to English when the browser language is not supported', () => {
    expect(session(nobody, { languages: ['de-DE', 'fr'] }).getState().guestLanguage).toBe('en')
    expect(session(nobody, { languages: [] }).getState().guestLanguage).toBe('en')
  })

  it('prefers what the visitor chose earlier', () => {
    const saved = { 'idea-discovery-rooms-language': 'en' }
    expect(session(nobody, { storage: saved, languages: ['tr'] }).getState().guestLanguage).toBe('en')
  })

  it('saves a language chosen on the sign-in page to the account, and leaves it alone otherwise', async () => {
    const chosen = session((url) => (url === '/api/auth/redeem' ? json(owner) : json([])), {
      languages: ['en'],
    })
    await chosen.redeem('t', 'en')
    expect(chosen.calls).toContain('PUT /api/me/language')
    expect(chosen.getState().me?.uiLanguage).toBe('en')

    const untouched = session((url) => (url === '/api/auth/redeem' ? json(owner) : json([])), {
      languages: ['en'],
    })
    await untouched.redeem('t', null)
    expect(untouched.calls).not.toContain('PUT /api/me/language')
    expect(untouched.getState().me?.uiLanguage).toBe('tr')
  })
})
