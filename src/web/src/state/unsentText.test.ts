import { describe, expect, it } from 'vitest'
import { createApiSession } from './apiSession'
import { forgetSent, forgetUnsent, leftBehind, readUnsent, saveUnsent, stillSentDraft } from './unsentText'

function fakeStorage() {
  const items = new Map<string, string>()
  return {
    items,
    getItem: (key: string) => items.get(key) ?? null,
    setItem: (key: string, value: string) => void items.set(key, value),
    removeItem: (key: string) => void items.delete(key),
  }
}

const here = { userId: 'u1', projectId: 'p1', number: 1 }
const refuse = () => {
  throw new Error('unavailable')
}
const broken = { getItem: refuse, setItem: refuse, removeItem: refuse }

describe('unsent text', () => {
  it('is kept for one person, project and conversation only', () => {
    const storage = fakeStorage()
    saveUnsent(here, 'Half a thought ', storage)
    expect(readUnsent(here, storage)).toBe('Half a thought ')
    expect(readUnsent({ ...here, userId: 'u2' }, storage)).toBe('')
    expect(readUnsent({ ...here, projectId: 'p2' }, storage)).toBe('')
    expect(readUnsent({ ...here, number: 2 }, storage)).toBe('')
  })

  it('is found, in the active conversation only, where it was left in the newest finished one', () => {
    const storage = fakeStorage()
    const list = [
      { number: 1, state: 'finished' as const },
      { number: 3, state: 'active' as const },
      { number: 2, state: 'finished' as const },
    ]
    const active = { ...here, number: 3 }
    expect(leftBehind(active, list, storage)).toBeNull()
    saveUnsent(here, 'Older', storage)
    saveUnsent({ ...here, number: 2 }, 'Newer', storage)
    expect(leftBehind(active, list, storage)).toEqual({ number: 2, text: 'Newer' })
    expect(leftBehind({ ...here, number: 2 }, list, storage)).toBeNull()
    expect(leftBehind(active, [], storage)).toBeNull()
    expect(leftBehind({ ...active, userId: 'u2' }, list, storage)).toBeNull()
    expect(leftBehind({ ...active, projectId: 'p2' }, list, storage)).toBeNull()
  })

  it('goes when the box is emptied, leaving nothing behind', () => {
    const storage = fakeStorage()
    saveUnsent(here, 'Half a thought', storage)
    saveUnsent(here, '  ', storage)
    expect(storage.items.size).toBe(0)
  })

  it('clears the composer only if the sent draft still occupies it, including carried text', () => {
    expect(stillSentDraft(2, ' Sent words ', 2, 2, 'Sent words')).toBe(true)
    expect(stillSentDraft(2, 'Newer words', 2, 2, 'Sent words')).toBe(false)
    expect(stillSentDraft(1, 'Sent words', 2, 1, 'Sent words')).toBe(true)
    expect(stillSentDraft(1, 'Newer words', 2, 1, 'Sent words')).toBe(false)
    expect(stillSentDraft(3, 'Sent words', 2, 1, 'Sent words')).toBe(false)
  })

  it('goes when sent, but not when something else was typed since', () => {
    const storage = fakeStorage()
    saveUnsent(here, 'Sent words\n', storage)
    forgetSent(here, 'Sent words', storage)
    expect(readUnsent(here, storage)).toBe('')
    saveUnsent(here, 'Newer words', storage)
    forgetSent(here, 'Sent words', storage)
    expect(readUnsent(here, storage)).toBe('Newer words')
  })

  it('is removed for the person signing out and nobody else', () => {
    const storage = fakeStorage()
    saveUnsent(here, 'Mine', storage)
    saveUnsent({ ...here, userId: 'u2' }, 'Theirs', storage)
    forgetUnsent('u1', storage)
    expect(readUnsent(here, storage)).toBe('')
    expect(readUnsent({ ...here, userId: 'u2' }, storage)).toBe('Theirs')
  })

  it('ignores what is not the shape it saved', () => {
    for (const stored of ['not json', '"text"', '["a"]', 'null', '{"p1/1":5}']) {
      const storage = fakeStorage()
      storage.items.set('idea-discovery-rooms-unsent:u1', stored)
      expect(readUnsent(here, storage)).toBe('')
    }
  })

  it('does nothing, without failing, when storage is unavailable', () => {
    expect(() => saveUnsent(here, 'Text', broken)).not.toThrow()
    expect(readUnsent(here, broken)).toBe('')
    expect(() => forgetSent(here, 'Text', broken)).not.toThrow()
    expect(() => forgetUnsent('u1', broken)).not.toThrow()
  })
})

describe('unsent text and the session', () => {
  const me = { id: 'u1', displayName: 'Ada', uiLanguage: 'en', isConsultant: false }

  async function signedIn(answers: Record<string, number>) {
    const storage = fakeStorage()
    const send = (async (url: string) => {
      const status = answers[url] ?? 200
      const body = url === '/api/auth/me' ? me : url === '/api/auth/csrf' ? { token: 't' } : []
      return new Response(status === 204 ? null : JSON.stringify(body), {
        status,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as typeof fetch
    const session = createApiSession({ fetch: send, storage })
    await session.start()
    saveUnsent(here, 'Half a thought', storage)
    return { session, storage }
  }

  it.each([204, 401])('is removed by signing out (%i)', async (status) => {
    const { session, storage } = await signedIn({ '/api/auth/sign-out': status })
    await session.signOut()
    expect(session.getState().status).toBe('signedOut')
    expect(readUnsent(here, storage)).toBe('')
  })

  it('stays when signing out fails', async () => {
    const { session, storage } = await signedIn({ '/api/auth/sign-out': 500 })
    await session.signOut()
    expect(readUnsent(here, storage)).toBe('Half a thought')
  })

  it('stays when the session just ends', async () => {
    const { session, storage } = await signedIn({ '/api/projects/p1/conversations/1/messages': 401 })
    await session.postMessage('p1', 1, 'Half a thought').catch(() => {})
    expect(session.getState().status).toBe('signedOut')
    expect(readUnsent(here, storage)).toBe('Half a thought')
  })
})
