import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { createApiSession } from './apiSession'
import { keepsRoom } from './roomRules'

// What a person meets when the server cannot be reached or fails.
type Handler = (url: string) => Response | Error

function session(handler: Handler) {
  const send = (async (input: RequestInfo | URL) => {
    const answer = handler(String(input))
    if (answer instanceof Error) throw answer
    return answer
  }) as typeof fetch
  return createApiSession({ fetch: send })
}

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
// A proxy's error page, as when the server is down.
const page = (status: number) => new Response('<h1>Bad gateway</h1>', { status })
const offline = () => new TypeError('offline')
const owner = { id: 'u1', displayName: 'Elif Yıldız', uiLanguage: 'tr', isConsultant: false }

describe('asking who is signed in', () => {
  it('means signed out only on a 401', async () => {
    const s = session(() => json({}, 401))
    await s.start()
    expect(s.getState().status).toBe('signedOut')
  })

  it.each([
    ['there is no connection', offline],
    ['the server fails', () => json({}, 500)],
    ['a proxy answers for a server that is down', () => page(502)],
  ])('does not mean signed out when %s', async (_name, answer) => {
    const s = session(answer)
    await s.start()
    expect(s.getState().status).toBe('unreachable')
  })

  it('signs the person in when trying again works', async () => {
    let up = false
    const s = session((url) => {
      if (!up) return offline()
      return url === '/api/auth/me' ? json(owner) : json([])
    })
    await s.start()
    up = true
    const retried = s.start()
    expect(s.getState().status).toBe('checking')
    await retried
    expect(s.getState().status).toBe('signedIn')
  })
})

describe('asking for a sign-in link', () => {
  const asking = (answer: () => Response | Error) =>
    session((url) => (url === '/api/auth/csrf' ? json({ token: 'T' }) : answer())).requestLink('a@b.co')

  it.each([
    ['there is no connection', offline, 'network'],
    ['there were too many tries', () => new Response(null, { status: 429 }), 'tooManyTries'],
    ['the server fails', () => json({}, 500), 'generic'],
  ])('fails when %s', async (_name, answer, key) => {
    await expect(asking(answer)).rejects.toMatchObject({ key })
  })

  it('fails when the server is down before the request is sent', async () => {
    await expect(session(() => page(502)).requestLink('a@b.co')).rejects.toMatchObject({ status: 502 })
  })

  it.each([202, 400, 404])('reads a %i as sent, whatever the address', async (status) => {
    await expect(asking(() => new Response(null, { status }))).resolves.toBeUndefined()
  })
})

describe('a language change that is not saved', () => {
  it('keeps the chosen language and says so, until a change is saved', async () => {
    let saves = false
    const s = session((url) => {
      if (url === '/api/auth/me') return json(owner)
      if (url === '/api/auth/csrf') return json({ token: 'T' })
      if (url === '/api/me/language') return saves ? new Response(null, { status: 204 }) : offline()
      return json([])
    })
    await s.start()
    s.setLanguage('en')
    await expect.poll(() => s.getState().actionError).toBe('languageNotSaved')
    expect(s.getState().me?.uiLanguage).toBe('en')

    saves = true
    s.setLanguage('en')
    await expect.poll(() => s.getState().languageSaves).toBe(1)
    expect(s.getState().actionError).toBeNull()
  })
})

describe('the room on screen after loading it again fails', () => {
  it('stays for the same project', () => {
    expect(keepsRoom('p1', 'p1', new ApiError(0, null))).toBe(true)
    expect(keepsRoom('p1', 'p1', new ApiError(500, null))).toBe(true)
  })

  it('goes when the person is signed out or the project is gone', () => {
    expect(keepsRoom('p1', 'p1', new ApiError(401, null))).toBe(false)
    expect(keepsRoom('p1', 'p1', new ApiError(404, null))).toBe(false)
  })

  it('is never another project’s', () => {
    expect(keepsRoom('p1', 'p2', new ApiError(0, null))).toBe(false)
    expect(keepsRoom(undefined, 'p2', new ApiError(0, null))).toBe(false)
  })
})
