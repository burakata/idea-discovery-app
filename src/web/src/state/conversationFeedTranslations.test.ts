import { describe, expect, it } from 'vitest'
import { toMessagePage } from '../api/room'
import type { ConversationSummary, MessagePage, RoomMessage } from './context'
import { createConversationFeed, replaceById, type FeedVisibility } from './conversationFeed'

const message = (id: string, translation: string | null = null, language: 'en' | 'tr' = 'en'): RoomMessage => ({
  id,
  authorId: 'u1',
  authorName: 'Ayla',
  authorRole: 'owner',
  authorLeft: false,
  text: `text ${id}`,
  language,
  translation,
  createdAt: '2026-11-20T10:00:00Z',
})

const settle = () => new Promise<void>((resolve) => setTimeout(resolve, 0))

describe('replaceById', () => {
  it('puts an updated message in the place of the held one and never adds an unknown one', () => {
    const held = [message('a'), message('b'), message('c')]
    const next = replaceById(held, [message('b', 'Merhaba'), message('zzz', 'not held')])
    expect(next.map((entry) => entry.id)).toEqual(['a', 'b', 'c'])
    expect(next[1].translation).toBe('Merhaba')
    expect(next[0]).toBe(held[0])
  })

  it('returns the same list when nothing held is updated', () => {
    const held = [message('a')]
    expect(replaceById(held, [])).toBe(held)
    expect(replaceById(held, [message('x', 'no')])).toBe(held)
  })
})

describe('the feed applies updated messages', () => {
  it('shows a translation that arrives after the message was read, without adding or duplicating anything', async () => {
    const conversations: ConversationSummary[] = [
      { number: 1, state: 'active', startedAt: '2026-11-20T10:00:00Z', finishedAt: null },
    ]
    const pages: MessagePage[] = [
      { messages: [message('a'), message('b')], cursor: '1-2-1000' },
      { messages: [], updated: [message('a', 'Merhaba'), message('ghost', 'unknown')], cursor: '1-2-6000' },
    ]
    let read = 0
    let run: (() => void) | undefined
    const visibility: FeedVisibility = { isHidden: () => false, subscribe: () => () => {} }
    const feed = createConversationFeed({
      projectId: 'p1',
      number: 1,
      conversations,
      source: { listConversations: async () => conversations, readMessages: async () => pages[read++] },
      timers: { set: (next) => ((run = next), 1), clear: () => {} },
      visibility,
    })

    feed.start()
    await settle()
    expect(feed.getState().messages.map((entry) => entry.translation)).toEqual([null, null])

    run?.()
    await settle()
    expect(feed.getState().messages.map((entry) => [entry.id, entry.translation])).toEqual([
      ['a', 'Merhaba'],
      ['b', null],
    ])
    feed.stop()
  })
})

describe('toMessagePage reads updated', () => {
  const row = (id: string, translation: string | null) => ({
    id, authorId: 'u1', authorName: 'Ayla', authorRole: 'owner', authorLeft: false,
    text: 'Hello.', language: 'en', translation, createdAt: '2026-11-20T10:00:00Z',
  })

  it('replaces deleted history but keeps a send that arrives during the read', async () => {
    const conversations: ConversationSummary[] = [
      { number: 1, state: 'active', startedAt: '2026-11-20T10:00:00Z', finishedAt: null },
    ]
    const pages: MessagePage[] = [
      { messages: [message('first'), message('deleted')], cursor: 'old' },
      toMessagePage({ messages: [row('first', null), row('replacement', null)], reset: true, cursor: 'new' }),
      { messages: [message('mine')], cursor: 'after-send' },
    ]
    const feed = createConversationFeed({
      projectId: 'p1', number: 1, conversations,
      source: { listConversations: async () => conversations, readMessages: async () => pages.shift()! },
      timers: { set: () => 1, clear: () => {} },
      visibility: { isHidden: () => false, subscribe: () => () => {} },
    })
    feed.start()
    await settle()
    feed.refresh()
    feed.add(1, message('mine'))
    await settle()
    expect(feed.getState().messages.map((entry) => entry.id)).toEqual(['first', 'replacement', 'mine'])
    feed.refresh()
    await settle()
    expect(feed.getState().messages.map((entry) => entry.id)).toEqual(['first', 'replacement', 'mine'])
    feed.stop()
  })

  it('parses updated like messages, and treats a missing list as empty', () => {
    const page = toMessagePage({ messages: [], updated: [row('a', 'Merhaba'), 'junk'], cursor: '1-1-5' })
    expect(page.updated?.map((entry) => entry.translation)).toEqual(['Merhaba'])
    expect(toMessagePage({ messages: [], cursor: '1-1' }).updated).toEqual([])
  })
})
