import { describe, expect, it } from 'vitest'
import { createApiSession } from './apiSession'
import { answerLeftBehind, forgetDraft, forgetUnsent, leftBehind, readDraft, saveDraft, stillSentDraft } from './unsentText'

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
const plain = (text: string) => ({ text, choice: null })
const answer = { text: 'Only before 10', choice: { messageId: 'm1', optionId: 'o1' } }

describe('unsent answers', () => {
  it('reports local storage failures instead of claiming the reply was saved', () => {
    expect(saveDraft(here, answer, fakeStorage())).toBe(true)
    expect(saveDraft(here, plain('Hello'), broken)).toBe(false)
    const storage = fakeStorage()
    saveDraft(here, answer, storage)
    expect(saveDraft(here, plain(''), { ...storage, removeItem: refuse })).toBe(false)
    expect(readDraft(here, storage)).toEqual(answer)
    expect(saveDraft(here, answer, { ...fakeStorage(), setItem: refuse })).toBe(false)
  })

  it.each(['', answer.text])('keeps the option and its note (%s) in just this discussion', (text) => {
    const storage = fakeStorage()
    const draft = { ...answer, text }
    saveDraft(here, draft, storage)
    expect(readDraft(here, storage)).toEqual(draft)
    expect(readDraft({ ...here, userId: 'u2' }, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, projectId: 'p2' }, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(plain(''))
    forgetDraft(here, draft, storage)
    expect(storage.items.size).toBe(0)
  })

  it('keeps only the option and message identifiers with the text, alongside older text drafts', () => {
    const storage = fakeStorage()
    const key = 'idea-discovery-rooms-unsent:u1'
    storage.items.set(key, '{"p1/2":"A thought"}')
    const choice = { ...answer.choice, label: 'Saturday' }
    saveDraft(here, { ...answer, choice }, storage)
    expect(JSON.parse(storage.getItem(key)!)).toEqual({ 'p1/1': answer, 'p1/2': 'A thought' })
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(plain('A thought'))
  })

  it('never carries a note without its answer into a new conversation', () => {
    const storage = fakeStorage()
    saveDraft(here, answer, storage)
    expect(leftBehind({ ...here, number: 2 }, [
      { number: 1, state: 'finished' },
      { number: 2, state: 'active' },
    ], storage)).toBeNull()
    expect(readDraft(here, storage)).toEqual(answer)
  })

  it.each(['', answer.text])('points only the writer to the finished answer, with note "%s"', (text) => {
    const storage = fakeStorage()
    const active = { ...here, number: 2 }
    const list = [{ number: 1, state: 'finished' as const }, { number: 2, state: 'active' as const }]
    const draft = { ...answer, text }
    saveDraft(here, draft, storage)
    expect(answerLeftBehind(active, list, storage)).toBe(1)
    expect(leftBehind(active, list, storage)).toBeNull()
    saveDraft(active, plain('In progress'), storage)
    expect(answerLeftBehind(active, list, storage)).toBe(1)
    expect(answerLeftBehind(here, list, storage)).toBeNull()
    expect(answerLeftBehind({ ...active, userId: 'u2' }, list, storage)).toBeNull()
    expect(answerLeftBehind({ ...active, projectId: 'p2' }, list, storage)).toBeNull()
    expect(readDraft(here, storage)).toEqual(draft)
    expect(readDraft(active, storage)).toEqual(plain('In progress'))
    forgetDraft(here, draft, storage)
    expect(answerLeftBehind(active, list, storage)).toBeNull()
  })

  it('only points to an answer if it is the newest draft in a finished conversation', () => {
    const storage = fakeStorage()
    const active = { ...here, number: 4 }
    const list = [
      { number: 1, state: 'finished' as const },
      { number: 4, state: 'active' as const },
      { number: 3, state: 'finished' as const },
      { number: 2, state: 'finished' as const },
    ]
    saveDraft(here, answer, storage)
    saveDraft({ ...here, number: 2 }, answer, storage)
    expect(answerLeftBehind(active, list, storage)).toBe(2)
    saveDraft({ ...here, number: 3 }, plain('Later'), storage)
    expect(answerLeftBehind(active, list, storage)).toBeNull()
    expect(leftBehind(active, list, storage)).toEqual({ number: 3, text: 'Later' })
    forgetDraft({ ...here, number: 3 }, plain('Later'), storage)
    expect(answerLeftBehind(active, list, storage)).toBe(2)
  })

  it('leaves a newer draft alone even when only its question or option changed', () => {
    const storage = fakeStorage()
    saveDraft(here, answer, storage)
    for (const sent of [
      { ...answer, choice: { ...answer.choice, messageId: 'm2' } },
      { ...answer, choice: { ...answer.choice, optionId: 'o2' } },
      { ...answer, text: 'Earlier' },
      plain(answer.text),
    ]) {
      expect(stillSentDraft(1, answer, 1, 1, sent)).toBe(false)
      forgetDraft(here, sent, storage)
      expect(readDraft(here, storage)).toEqual(answer)
    }
    forgetDraft(here, { ...answer, text: ' Only before 10 ' }, storage)
    expect(storage.items.size).toBe(0)
  })

  it('keeps the note after clearing the choice, then clears both on sign-out', () => {
    const storage = fakeStorage()
    saveDraft(here, answer, storage)
    saveDraft(here, plain(answer.text), storage)
    expect(readDraft(here, storage)).toEqual(plain(answer.text))
    saveDraft(here, answer, storage)
    forgetUnsent(here.userId, storage)
    expect(storage.items.size).toBe(0)
  })

  it('never restores a malformed answer as a plain note', () => {
    const storage = fakeStorage()
    for (const choice of [null, {}, { messageId: 1, optionId: 'o1' }, { messageId: 'm1', optionId: ' ' }]) {
      storage.items.set('idea-discovery-rooms-unsent:u1', JSON.stringify({ 'p1/1': { text: answer.text, choice } }))
      expect(readDraft(here, storage)).toEqual(plain(''))
    }
  })

  it('replaces invalid JSON on the next save but never overwrites storage it cannot read', () => {
    const storage = fakeStorage()
    storage.items.set('idea-discovery-rooms-unsent:u1', 'not json')
    saveDraft(here, answer, storage)
    expect(readDraft(here, storage)).toEqual(answer)
    saveDraft(here, plain('New'), { ...storage, getItem: refuse })
    expect(readDraft(here, storage)).toEqual(answer)
  })
})

describe('unsent text', () => {
  it('is kept for one person, project and conversation only', () => {
    const storage = fakeStorage()
    saveDraft(here, plain('Half a thought '), storage)
    expect(readDraft(here, storage)).toEqual(plain('Half a thought '))
    expect(readDraft({ ...here, userId: 'u2' }, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, projectId: 'p2' }, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(plain(''))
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
    saveDraft(here, plain('Older'), storage)
    saveDraft({ ...here, number: 2 }, plain('Newer'), storage)
    expect(leftBehind(active, list, storage)).toEqual({ number: 2, text: 'Newer' })
    expect(leftBehind({ ...here, number: 2 }, list, storage)).toBeNull()
    expect(leftBehind(active, [], storage)).toBeNull()
    expect(leftBehind({ ...active, userId: 'u2' }, list, storage)).toBeNull()
    expect(leftBehind({ ...active, projectId: 'p2' }, list, storage)).toBeNull()
  })

  it('goes when the box is emptied, leaving nothing behind', () => {
    const storage = fakeStorage()
    saveDraft(here, plain('Half a thought'), storage)
    saveDraft(here, plain('  '), storage)
    expect(storage.items.size).toBe(0)
  })

  it('clears the composer only if the sent draft still occupies it, including carried text', () => {
    expect(stillSentDraft(2, plain(' Sent words '), 2, 2, plain('Sent words'))).toBe(true)
    expect(stillSentDraft(2, plain('Newer words'), 2, 2, plain('Sent words'))).toBe(false)
    expect(stillSentDraft(1, plain('Sent words'), 2, 1, plain('Sent words'))).toBe(true)
    expect(stillSentDraft(1, plain('Newer words'), 2, 1, plain('Sent words'))).toBe(false)
    expect(stillSentDraft(3, plain('Sent words'), 2, 1, plain('Sent words'))).toBe(false)
  })

  it('goes when sent, but not when something else was typed since', () => {
    const storage = fakeStorage()
    saveDraft(here, plain('Sent words\n'), storage)
    forgetDraft(here, plain('Sent words'), storage)
    expect(readDraft(here, storage)).toEqual(plain(''))
    saveDraft(here, plain('Newer words'), storage)
    forgetDraft(here, plain('Sent words'), storage)
    expect(readDraft(here, storage)).toEqual(plain('Newer words'))
  })

  it('is removed for the person signing out and nobody else', () => {
    const storage = fakeStorage()
    saveDraft(here, plain('Mine'), storage)
    saveDraft({ ...here, userId: 'u2' }, plain('Theirs'), storage)
    forgetUnsent('u1', storage)
    expect(readDraft(here, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, userId: 'u2' }, storage)).toEqual(plain('Theirs'))
  })

  it('ignores what is not the shape it saved', () => {
    for (const stored of ['not json', '"text"', '["a"]', 'null', '{"p1/1":5}']) {
      const storage = fakeStorage()
      storage.items.set('idea-discovery-rooms-unsent:u1', stored)
      expect(readDraft(here, storage)).toEqual(plain(''))
    }
  })

  it('does nothing, without failing, when storage is unavailable', () => {
    expect(() => saveDraft(here, plain('Text'), broken)).not.toThrow()
    expect(readDraft(here, broken)).toEqual(plain(''))
    expect(() => forgetDraft(here, plain('Text'), broken)).not.toThrow()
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
    saveDraft(here, plain('Half a thought'), storage)
    saveDraft({ ...here, number: 2 }, answer, storage)
    return { session, storage }
  }

  it.each([204, 401])('is removed by signing out (%i)', async (status) => {
    const { session, storage } = await signedIn({ '/api/auth/sign-out': status })
    await session.signOut()
    expect(session.getState().status).toBe('signedOut')
    expect(readDraft(here, storage)).toEqual(plain(''))
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(plain(''))
  })

  it('stays when signing out fails', async () => {
    const { session, storage } = await signedIn({ '/api/auth/sign-out': 500 })
    await session.signOut()
    expect(readDraft(here, storage)).toEqual(plain('Half a thought'))
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(answer)
  })

  it('stays when the session just ends', async () => {
    const { session, storage } = await signedIn({ '/api/projects/p1/conversations/1/messages': 401 })
    await session.postMessage('p1', 1, 'Half a thought').catch(() => {})
    expect(session.getState().status).toBe('signedOut')
    expect(readDraft(here, storage)).toEqual(plain('Half a thought'))
    expect(readDraft({ ...here, number: 2 }, storage)).toEqual(answer)
  })
})
