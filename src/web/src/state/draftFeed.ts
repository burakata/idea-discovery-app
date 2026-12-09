// Burak's drafts kept up to date by polling, as plain code so its rules can be tested without
// React or real timers; the same pattern as conversationFeed.ts.
//
// - It reads the list at once, then every few seconds while the page is visible; while the
//   page is hidden it waits, and when it is back it catches up at once.
// - The summary suggestions are read in the same round, so one loop serves both.
// - While paused (Burak is editing) it does not read, so nothing under his hands changes.
// - A failed round sets `retrying`; the next round tries again and a success clears it.
// - A 401 already signs the person out (the api client), and a 404 means the project is gone
//   (the room's layout sends the person away), so the feed only stops.
import { ApiError } from '../api/client'
import type { Draft, ProposalList } from './context'
import { POLL_INTERVAL_MS, browserTimers, browserVisibility, type FeedTimers, type FeedVisibility } from './conversationFeed'

export const noProposals: ProposalList = { run: null, proposals: [] }

export interface DraftFeedState {
  drafts: Draft[]
  // The Lead's summary suggestions, read in the same round as the drafts.
  proposals: ProposalList
  // The first read has arrived.
  loaded: boolean
  retrying: boolean
}

export interface DraftFeedOptions {
  projectId: string
  // Without listProposals only drafts are read.
  source: {
    listDrafts: (projectId: string) => Promise<Draft[]>
    listProposals?: (projectId: string) => Promise<ProposalList>
  }
  intervalMs?: number
  timers?: FeedTimers
  visibility?: FeedVisibility
}

export function createDraftFeed(options: DraftFeedOptions) {
  const { projectId, source } = options
  const intervalMs = options.intervalMs ?? POLL_INTERVAL_MS
  const timers = options.timers ?? browserTimers
  const visibility = options.visibility ?? browserVisibility

  let state: DraftFeedState = { drafts: [], proposals: noProposals, loaded: false, retrying: false }
  const listeners = new Set<() => void>()
  let timer: unknown
  let stopped = true
  let paused = false
  let running = false
  let again = false
  let stopListening: (() => void) | undefined

  function publish(change: Partial<DraftFeedState>) {
    state = { ...state, ...change }
    listeners.forEach((listener) => listener())
  }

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
    try {
      do {
        again = false
        // Paused: nothing is read, and the next round after the pause ends catches up.
        if (paused) break
        try {
          const [drafts, proposals] = await Promise.all([
            source.listDrafts(projectId),
            source.listProposals?.(projectId),
          ])
          if (stopped) return
          // A pause that began during the read keeps what is on screen as it was.
          if (!paused) publish({ drafts, ...(proposals ? { proposals } : {}), loaded: true, retrying: false })
        } catch (failure) {
          if (stopped) return
          if (failure instanceof ApiError && (failure.status === 401 || failure.status === 404)) {
            feed.stop()
            return
          }
          publish({ retrying: true })
        }
      } while (again && !stopped)
    } finally {
      running = false
      schedule()
    }
  }

  function onVisibility() {
    if (stopped) return
    stopTimer()
    if (!visibility.isHidden()) void round()
  }

  const feed = {
    getState: () => state,

    subscribe: (listener: () => void) => {
      listeners.add(listener)
      return () => {
        listeners.delete(listener)
      }
    },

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

    // While Burak edits a draft the list is left alone; ending the pause reads at once.
    setPaused(next: boolean) {
      if (paused === next) return
      paused = next
      if (!next && !stopped) void round()
    },

    // Reads now, outside the usual rhythm: after Burak acted, or after a refusal.
    refresh() {
      void round()
    },
  }

  return feed
}

export type DraftFeed = ReturnType<typeof createDraftFeed>
