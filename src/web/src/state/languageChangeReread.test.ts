import { describe, expect, it } from 'vitest'
import { createApiSession } from './apiSession'
import type { ConversationSummary, MessagePage, RoomMessage } from './context'
import { createConversationFeed, type FeedVisibility } from './conversationFeed'

const message = (id: string, translation: string | null): RoomMessage => ({
  id,
  authorId: 'u1',
  authorName: 'Ayla',
  authorRole: 'owner',
  authorLeft: false,
  text: `text ${id}`,
  language: 'en',
  translation,
  createdAt: '2026-11-20T10:00:00Z',
})

const me = { id: 'u1', displayName: 'Ayla', uiLanguage: 'en', isConsultant: false }
const settle = () => new Promise<void>((resolve) => setTimeout(resolve, 0))

describe('a language change re-reads the discussion', () => {
  it('replaces held messages with a full read once the change is saved, and not before', async () => {
    const conversations: ConversationSummary[] = [
      { number: 1, state: 'active', startedAt: '2026-11-20T10:00:00Z', finishedAt: null },
    ]
    const reads: Array<string | undefined> = []
    let language: 'en' | 'tr' = 'en'
    const readMessages = async (_id: string, _n: number, cursor?: string): Promise<MessagePage> => {
      reads.push(cursor)
      const translation = language === 'tr' ? 'Merhaba' : null
      return { messages: [message('a', translation)], cursor: '1-1-1000' }
    }

    let saved: () => void = () => {}
    const put = new Promise<void>((resolve) => (saved = resolve))
    const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === '/api/auth/csrf') return new Response(JSON.stringify({ token: 'T' }), { status: 200 })
      if (init?.method === 'PUT') {
        await put
        language = 'tr'
        return new Response(null, { status: 204 })
      }
      return String(input) === '/api/auth/me' ? new Response(JSON.stringify(me), { status: 200 }) : new Response('[]', { status: 200 })
    }) as typeof fetch
    const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
    await session.start()

    const visibility: FeedVisibility = { isHidden: () => true, subscribe: () => () => {} }
    const feed = createConversationFeed({
      projectId: 'p1',
      number: 1,
      conversations,
      source: { listConversations: async () => conversations, readMessages },
      timers: { set: () => 1, clear: () => {} },
      visibility,
    })
    // What apiStore and the discussion do: re-read when the saved count changes.
    let seen = session.getState().languageSaves
    session.subscribe(() => {
      const now = session.getState().languageSaves
      if (now !== seen) {
        seen = now
        feed.reload()
      }
    })

    feed.start()
    await settle()
    expect(feed.getState().messages[0].translation).toBeNull()
    expect(reads).toEqual([undefined])

    // Changed on screen, not yet saved: no read.
    session.setLanguage('tr')
    await settle()
    expect(reads).toEqual([undefined])
    expect(feed.getState().messages[0].translation).toBeNull()

    // Saved: the whole conversation is read again, from no cursor.
    saved()
    await settle()
    await settle()
    expect(reads).toEqual([undefined, undefined])
    expect(feed.getState().messages.map((entry) => entry.translation)).toEqual(['Merhaba'])
    feed.stop()
  })

  it('does not re-read when saving the language fails', async () => {
    const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === '/api/auth/csrf') return new Response(JSON.stringify({ token: 'T' }), { status: 200 })
      if (init?.method === 'PUT') return new Response('{}', { status: 500 })
      return String(input) === '/api/auth/me' ? new Response(JSON.stringify(me), { status: 200 }) : new Response('[]', { status: 200 })
    }) as typeof fetch
    const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
    await session.start()
    session.setLanguage('tr')
    await settle()
    await settle()
    expect(session.getState().languageSaves).toBe(0)
  })
})
