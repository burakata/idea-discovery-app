// Connects the plain draft feed (draftFeed.ts) to React. The room's layout runs one feed for
// Burak (the badge and the queue share it) and hands it down through DraftsContext; owners
// get none: with `enabled` false no feed is made and no draft is ever requested.
import { createContext, useContext, useEffect, useRef, useState, useSyncExternalStore } from 'react'
import type { AgentRun, Draft, OutputDraft, ProposalList } from './context'
import { createDraftFeed, type DraftFeed } from './draftFeed'

export interface DraftsView {
  drafts: Draft[]
  proposals: ProposalList
  agentRuns: AgentRun[]
  outputDrafts: OutputDraft[]
  loaded: boolean
  retrying: boolean
  refresh: () => void
  // Held while Burak edits a draft, so a poll does not reset his text; call the result to let go.
  pause: () => () => void
}

// Null for anyone but Burak.
export const DraftsContext = createContext<DraftsView | null>(null)

export function useDrafts(): DraftsView | null {
  return useContext(DraftsContext)
}

export function useDraftFeed(
  projectId: string,
  enabled: boolean,
  source: {
    listDrafts: (projectId: string) => Promise<Draft[]>
    listProposals: (projectId: string) => Promise<ProposalList>
    listAgentRuns: (projectId: string) => Promise<AgentRun[]>
    listOutputDrafts: (projectId: string) => Promise<OutputDraft[]>
  },
  intervalMs?: number,
): DraftsView | null {
  const [feed, setFeed] = useState<DraftFeed | null>(null)
  const state = useSyncExternalStore(
    (listener) => feed?.subscribe(listener) ?? (() => {}),
    () => feed?.getState() ?? null,
  )

  // The newest calls, whichever render made them, so the feed is not made again for them.
  const latest = useRef(source)
  latest.current = source

  useEffect(() => {
    if (!enabled) return
    const made = createDraftFeed({
      projectId,
      intervalMs,
      source: {
        listDrafts: (id) => latest.current.listDrafts(id),
        listProposals: (id) => latest.current.listProposals(id),
        listAgentRuns: (id) => latest.current.listAgentRuns(id),
        listOutputDrafts: (id) => latest.current.listOutputDrafts(id),
      },
    })
    made.start()
    setFeed(made)
    return () => {
      made.stop()
      setFeed(null)
    }
  }, [projectId, enabled, intervalMs])

  if (!enabled || !feed || !state) return null
  return { ...state, refresh: feed.refresh, pause: feed.pause }
}
