// The discussion's messages kept up to date by polling, as plain code so its rules can be
// tested without React or real timers (an Observer, like apiSession.ts). Both builds use it.
//
// - It first reads the whole shown conversation.
// - Every few seconds, while the page is visible, it reads what follows the cursor and
//   re-reads the conversation list. While the page is hidden it waits, and when the page
//   comes back it catches up at once.
// - A message is never shown twice: messages merge by id.
// - A translation arrives after its message was read: the page's `updated` messages replace
//   the ones held with the same id, in place. One that is not held is never added.
// - A finished conversation cannot change, so its messages are not polled again (the list
//   still is, so a newly started conversation shows up), except that while a held message still
//   awaits its translation for this reader it is read again at a slow rhythm, a bounded number
//   of times when nothing new comes.
// - A failed round sets `retrying`; the next round tries again and a success clears it.
// - A 401 already signs the person out (the api client), so the feed only stops. A 404 means
//   the project or conversation is gone: the feed stops and sets `gone`, and the screen sends
//   the person to their list, as the room's layout does.
import { ApiError } from '../api/client'
import type { ConversationSummary, MessagePage, RoomMessage } from './context'

export const POLL_INTERVAL_MS = 5000
// The demo's scripted assistant answers within seconds, so its screens look again sooner.
export const DEMO_POLL_MS = 1000
// A finished conversation waiting on a translation is read once every this many rounds (6 x the
// interval): translations take a few seconds to a minute, so a slow look is enough.
export const TRANSLATION_READ_EVERY = 6
// ...and given up after this many such reads that bring nothing new: a translation can fail for
// good (the worker has an attempt limit), and the feed must not read for ever. 10 x 30 s = 5 min.
export const MAX_IDLE_TRANSLATION_READS = 10

export interface FeedSource {
  listConversations: (projectId: string) => Promise<ConversationSummary[]>
  readMessages: (projectId: string, number: number, cursor?: string) => Promise<MessagePage>
}

export interface FeedTimers {
  set: (run: () => void, ms: number) => unknown
  clear: (handle: unknown) => void
}

export interface FeedVisibility {
  isHidden: () => boolean
  // Calls back whenever the page is shown or hidden. Returns how to stop listening.
  subscribe: (listener: () => void) => () => void
}

export interface FeedState {
  messages: RoomMessage[]
  conversations: ConversationSummary[]
  // The first read of the shown conversation has arrived.
  loaded: boolean
  // The last round failed; the next one tries again.
  retrying: boolean
  // A read got a 404: the project is gone or this person is no longer in it.
  gone: boolean
}

export interface FeedOptions {
  projectId: string
  // The conversation to show, and the list the room was loaded with.
  number: number
  conversations: ConversationSummary[]
  source: FeedSource
  // The reader's language now. A message in another language with no translation yet awaits one.
  // Without it, a finished conversation is never read again.
  language?: () => string | undefined
  intervalMs?: number
  timers?: FeedTimers
  visibility?: FeedVisibility
}

export const browserTimers: FeedTimers = {
  set: (run, ms) => setTimeout(run, ms),
  clear: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>),
}

export const browserVisibility: FeedVisibility = {
  isHidden: () => document.visibilityState === 'hidden',
  subscribe: (listener) => {
    document.addEventListener('visibilitychange', listener)
    return () => document.removeEventListener('visibilitychange', listener)
  },
}

// New messages joined to those already held: ones already held (by id) are left out.
export function mergeById(held: RoomMessage[], incoming: RoomMessage[]): RoomMessage[] {
  const seen = new Set(held.map((message) => message.id))
  const added: RoomMessage[] = []
  for (const message of incoming) {
    if (seen.has(message.id)) continue
    seen.add(message.id)
    added.push(message)
  }
  return added.length === 0 ? held : [...held, ...added]
}

// The held messages with those of `updated` that are held (by id) put in their place. Order and
// length stay; an updated message that is not held is left out.
export function replaceById(held: RoomMessage[], updated: RoomMessage[]): RoomMessage[] {
  if (updated.length === 0) return held
  const byId = new Map(updated.map((message) => [message.id, message]))
  let changed = false
  const next = held.map((message) => {
    const replacement = byId.get(message.id)
    if (!replacement) return message
    changed = true
    return replacement
  })
  return changed ? next : held
}

export function createConversationFeed(options: FeedOptions) {
  const { projectId, source } = options
  const intervalMs = options.intervalMs ?? POLL_INTERVAL_MS
  const timers = options.timers ?? browserTimers
  const visibility = options.visibility ?? browserVisibility

  let number = options.number
  // What the server has given us, in its order; and what this person sent that no read has
  // returned yet. They are shown in that order: a message sent here that the server has not
  // listed yet goes last, and drops out of the second list once a read returns it.
  let confirmed: RoomMessage[] = []
  let pending: RoomMessage[] = []
  let cursor: string | undefined
  let conversations = options.conversations
  let loaded = false
  let retrying = false
  let gone = false
  // The shown conversation is finished and the last read after that has succeeded.
  let settled = false
  // Rounds since the last slow read, and slow reads in a row that brought nothing new.
  let roundsQuiet = 0
  let idleReads = 0

  let state: FeedState = snapshot()
  const listeners = new Set<() => void>()
  let timer: unknown
  let running = false
  let again = false
  let stopped = true
  // Changes when the shown conversation does, so an answer for the old one is ignored.
  let epoch = 0
  let stopListening: (() => void) | undefined

  function snapshot(): FeedState {
    return { messages: mergeById(confirmed, pending), conversations, loaded, retrying, gone }
  }

  function publish() {
    state = snapshot()
    listeners.forEach((listener) => listener())
  }

  const awaitsTranslation = () => {
    const language = options.language?.()
    return language !== undefined && confirmed.some((entry) => entry.language !== language && entry.translation === null)
  }

  // Settled: a read only while a translation is awaited, on every TRANSLATION_READ_EVERY-th round.
  function slowReadDue() {
    if (!awaitsTranslation() || idleReads >= MAX_IDLE_TRANSLATION_READS) return false
    roundsQuiet += 1
    if (roundsQuiet < TRANSLATION_READ_EVERY) return false
    roundsQuiet = 0
    return true
  }

  const isFinished = () => conversations.find((entry) => entry.number === number)?.state === 'finished'

  function stopTimer() {
    if (timer !== undefined) timers.clear(timer)
    timer = undefined
  }

  function schedule() {
    stopTimer()
    if (stopped || visibility.isHidden()) return
    timer = timers.set(() => {
      timer = undefined
      void round()
    }, intervalMs)
  }

  async function round() {
    if (stopped) return
    if (running) {
      again = true
      return
    }
    running = true
    const mine = epoch
    try {
      do {
        again = false
        try {
          // The first read of a conversation uses the list the screen already has.
          if (cursor !== undefined) {
            const list = await source.listConversations(projectId)
            if (stopped || mine !== epoch) return
            conversations = list
          }
          // A conversation needs no more message reads only once a read has succeeded after
          // the list said it was finished: a message sent just before it finished is then
          // not missed, even if that read failed and has to be tried again.
          if (!settled || slowReadDue()) {
            const listedFinished = isFinished()
            const page = await source.readMessages(projectId, number, cursor)
            if (stopped || mine !== epoch) return
            const news = page.messages.length > 0 || (page.updated?.length ?? 0) > 0
            if (settled) idleReads = news ? 0 : idleReads + 1
            // A deletion invalidated earlier messages. Replace only what the server had
            // confirmed, keeping a concurrent send until the server lists it too.
            confirmed = replaceById(mergeById(page.reset ? [] : confirmed, page.messages), page.updated ?? [])
            const ids = new Set(page.messages.map((message) => message.id))
            pending = pending.filter((message) => !ids.has(message.id))
            cursor = page.cursor
            loaded = true
            settled = listedFinished
          }
          retrying = false
        } catch (failure) {
          if (stopped || mine !== epoch) return
          if (failure instanceof ApiError && (failure.status === 401 || failure.status === 404)) {
            gone = failure.status === 404
            publish()
            feed.stop()
            return
          }
          retrying = true
        }
        publish()
      } while (again && !stopped && mine === epoch)
    } finally {
      // A round for an older conversation leaves everything to the one show() started.
      if (mine === epoch) {
        running = false
        schedule()
      }
    }
  }

  function onVisibility() {
    if (stopped) return
    if (visibility.isHidden()) {
      stopTimer()
      return
    }
    // Back on the page: catch up at once, then carry on.
    stopTimer()
    void round()
  }

  const feed = {
    getState: () => state,

    subscribe: (listener: () => void) => {
      listeners.add(listener)
      return () => {
        listeners.delete(listener)
      }
    },

    // Reads the whole conversation now and keeps it up to date until stop().
    start() {
      if (!stopped) return
      stopped = false
      stopListening = visibility.subscribe(onVisibility)
      void round()
    },

    stop() {
      stopped = true
      stopTimer()
      stopListening?.()
      stopListening = undefined
    },

    // Shows another conversation of the same project: its whole text is read first.
    show(next: number) {
      if (next === number) return
      number = next
      feed.reload()
    },

    // Forgets what is held and reads the shown conversation in full again: after the reader's
    // language changed, so every message carries the translation for the new language.
    reload() {
      epoch += 1
      confirmed = []
      pending = []
      cursor = undefined
      settled = false
      roundsQuiet = 0
      idleReads = 0
      loaded = false
      retrying = false
      running = false
      again = false
      publish()
      if (!stopped) {
        stopTimer()
        void round()
      }
    },

    // A message this person has just sent to conversation `to`: shown at once, and merged by id when
    // a read returns it. Left out when another conversation is shown now (the person moved on while
    // it was being sent); reading that conversation later shows it.
    add(to: number, message: RoomMessage) {
      if (to !== number) return
      if (confirmed.some((entry) => entry.id === message.id) || pending.some((entry) => entry.id === message.id)) return
      pending = [...pending, message]
      publish()
    },

    // Reads now, outside the usual rhythm: after this person finished or started a conversation,
    // or when a send showed it was finished.
    refresh() {
      void round()
    },
  }

  return feed
}

export type ConversationFeed = ReturnType<typeof createConversationFeed>
