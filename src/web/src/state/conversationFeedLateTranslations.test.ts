import { describe, expect, it } from 'vitest'
import type { ConversationSummary, MessagePage, RoomMessage } from './context'
import { createConversationFeed, MAX_IDLE_TRANSLATION_READS, TRANSLATION_READ_EVERY } from './conversationFeed'

const message = (id: string, language: 'en' | 'tr', translation: string | null): RoomMessage => ({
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

const finished: ConversationSummary = {
  number: 1,
  state: 'finished',
  startedAt: '2026-11-10T10:00:00Z',
  finishedAt: '2026-11-19T10:00:00Z',
}

const settle = () => new Promise<void>((resolve) => setTimeout(resolve, 0))

function setup(held: RoomMessage[]) {
  const server = { held, updated: [] as RoomMessage[] }
  let reads = 0
  let lists = 0
  const source = {
    listConversations: async () => {
      lists += 1
      return [finished]
    },
    readMessages: async (_p: string, _n: number, cursor?: string): Promise<MessagePage> => {
      reads += 1
      // Only the first read returns the messages; later ones return what changed since.
      const page: MessagePage = cursor === undefined
        ? { messages: server.held, cursor: 'c' }
        : { messages: [], cursor: 'c', updated: server.updated }
      return page
    },
  }
  const waiting: (() => void)[] = []
  const feed = createConversationFeed({
    projectId: 'p1',
    number: 1,
    conversations: [finished],
    source,
    language: () => 'tr',
    timers: { set: (run) => waiting.push(run), clear: () => {} },
    visibility: { isHidden: () => false, subscribe: () => () => {} },
  })
  const rounds = async (count: number) => {
    for (let i = 0; i < count; i += 1) {
      waiting.shift()?.()
      await settle()
    }
  }
  return { feed, server, rounds, reads: () => reads, lists: () => lists }
}

describe('a finished conversation whose translations arrive later', () => {
  it('reads again at the slow rhythm and shows the translation from `updated`', async () => {
    const { feed, server, rounds, reads, lists } = setup([message('a', 'en', null)])
    feed.start()
    await settle()
    expect(reads()).toBe(1)

    await rounds(TRANSLATION_READ_EVERY - 1)
    expect(reads()).toBe(1) // not yet
    expect(lists()).toBe(TRANSLATION_READ_EVERY - 1) // the list keeps its normal rhythm

    server.updated = [message('a', 'en', 'metin a')]
    await rounds(1)
    expect(reads()).toBe(2)
    expect(feed.getState().messages[0].translation).toBe('metin a')
    feed.stop()
  })

  it('does not read messages again when nothing awaits a translation', async () => {
    const { feed, rounds, reads } = setup([message('a', 'tr', null), message('b', 'en', 'metin b')])
    feed.start()
    await settle()
    await rounds(TRANSLATION_READ_EVERY * 3)
    expect(reads()).toBe(1)
    feed.stop()
  })

  it('stops reading after a bounded number of reads that bring nothing new', async () => {
    const { feed, rounds, reads } = setup([message('a', 'en', null)])
    feed.start()
    await settle()
    await rounds(TRANSLATION_READ_EVERY * (MAX_IDLE_TRANSLATION_READS + 5))
    expect(reads()).toBe(1 + MAX_IDLE_TRANSLATION_READS)
    feed.stop()
  })
})
