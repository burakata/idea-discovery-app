// Burak's drafts kept up to date by polling, as plain code so its rules can be tested without
// React or real timers; the same pattern as conversationFeed.ts.
//
// - It reads the list at once, then every few seconds while the page is visible; while the
//   page is hidden it waits, and when it is back it catches up at once.
// - The summary suggestions and the specialists' runs are read in the same round, so one loop serves both.
// - While paused (Burak is editing) it does not read, so nothing under his hands changes.
// - A failed round sets `retrying`; the next round tries again and a success clears it.
// - A 401 already signs the person out (the api client), and a 404 means the project is gone
//   (the room's layout sends the person away), so the feed only stops.
import { ApiError } from '../api/client'
import type { AgentRun, Draft, OutputDraft, ProposalList } from './context'
import { POLL_INTERVAL_MS, browserTimers, browserVisibility, type FeedTimers, type FeedVisibility } from './conversationFeed'

export const noProposals: ProposalList = { run: null, proposals: [] }

export interface DraftFeedState {
  drafts: Draft[]
  // The Lead's summary suggestions, read in the same round as the drafts.
  proposals: ProposalList
  // The private specialists' runs, newest first, read in the same round.
  agentRuns: AgentRun[]
  // The Summary Editor's drafts that wait, read in the same round.
  outputDrafts: OutputDraft[]
  // The first read has arrived.
  loaded: boolean
  retrying: boolean
}

export interface DraftFeedOptions {
  projectId: string
  // Optional only so the feed can be tested on drafts alone; the app always passes both.
  source: {
    listDrafts: (projectId: string) => Promise<Draft[]>
    listProposals?: (projectId: string) => Promise<ProposalList>
    listAgentRuns?: (projectId: string) => Promise<AgentRun[]>
    listOutputDrafts?: (projectId: string) => Promise<OutputDraft[]>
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

  let state: DraftFeedState = { drafts: [], proposals: noProposals, agentRuns: [], outputDrafts: [], loaded: false, retrying: false }
  const listeners = new Set<() => void>()
  let timer: unknown
  let stopped = true
  // How many cards hold a pause (each one Burak is editing); the feed reads only when none does.
  let pauses = 0
  const isPaused = () => pauses > 0
  let running = false
  let again = false
  let stopListening: (() => void) | undefined
  let flagRelease: (() => void) | undefined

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
        if (isPaused()) break
        try {
          const [drafts, proposals, agentRuns, outputDrafts] = await Promise.all([
            source.listDrafts(projectId),
            source.listProposals?.(projectId),
            source.listAgentRuns?.(projectId),
            source.listOutputDrafts?.(projectId),
          ])
          if (stopped) return
          // A pause that began during the read keeps what is on screen as it was.
          if (!isPaused()) publish({ drafts, ...(proposals ? { proposals } : {}), ...(agentRuns ? { agentRuns } : {}), ...(outputDrafts ? { outputDrafts } : {}), loaded: true, retrying: false })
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

    // While Burak edits a draft the list is left alone. Each holder gets its own release, so one
    // card closing does not resume reading under another that is still open; the last release reads at once.
    pause() {
      pauses += 1
      let released = false
      return () => {
        if (released) return
        released = true
        pauses -= 1
        if (pauses === 0 && !stopped) void round()
      }
    },

    // One holder's pause as a flag.
    setPaused(next: boolean) {
      if (next === (flagRelease !== undefined)) return
      if (next) flagRelease = feed.pause()
      else {
        flagRelease?.()
        flagRelease = undefined
      }
    },

    // Reads now, outside the usual rhythm: after Burak acted, or after a refusal.
    refresh() {
      void round()
    },
  }

  return feed
}

export type DraftFeed = ReturnType<typeof createDraftFeed>
