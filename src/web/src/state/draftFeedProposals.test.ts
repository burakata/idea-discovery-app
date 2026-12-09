import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { ProposalList, SummaryProposal } from './context'
import { createDraftFeed, noProposals } from './draftFeed'
import { proposalsWriting, waitingTotal } from './draftRules'

const settle = () => new Promise((resolve) => setTimeout(resolve, 0))

const proposal: SummaryProposal = {
  id: 'p1',
  action: 'add',
  group: 'early',
  text: { en: 'A', tr: 'B' },
  statementId: null,
  statementText: null,
  stale: false,
  sources: [],
}

function feedWith(listProposals?: () => Promise<ProposalList>) {
  const feed = createDraftFeed({
    projectId: 'p1',
    timers: { set: () => 1, clear: () => {} },
    visibility: { isHidden: () => false, subscribe: () => () => {} },
    source: { listDrafts: async () => [], listProposals },
  })
  feed.start()
  return feed
}

describe('the draft feed with the summary suggestions', () => {
  it('reads the suggestions in the same round as the drafts', async () => {
    const list: ProposalList = { run: null, proposals: [proposal] }
    const feed = feedWith(async () => list)
    await settle()
    expect(feed.getState()).toMatchObject({ loaded: true, retrying: false, proposals: list })
    feed.stop()
  })

  it('keeps working with drafts only when no suggestions are offered', async () => {
    const feed = feedWith()
    await settle()
    expect(feed.getState()).toMatchObject({ loaded: true, proposals: noProposals })
    feed.stop()
  })

  it('says it is retrying when only the suggestions cannot be read', async () => {
    const feed = feedWith(async () => {
      throw new ApiError(500, null)
    })
    await settle()
    expect(feed.getState()).toMatchObject({ loaded: false, retrying: true })
    feed.stop()
  })
})

describe('what waits for Burak', () => {
  it('counts each suggestion that is ready besides the draft', () => {
    expect(waitingTotal([], { run: null, proposals: [proposal, { ...proposal, id: 'p2' }] })).toBe(2)
    expect(waitingTotal([], noProposals)).toBe(0)
  })

  it('knows a run is being written only while it is queued or drafting', () => {
    const run = (state: 'queued' | 'drafting' | 'done' | 'failed') => ({
      run: { id: 'r', state, failureReason: null, conversationNumber: 1, createdAt: '' },
      proposals: [],
    })
    expect(['queued', 'drafting', 'done', 'failed'].map((s) => proposalsWriting(run(s as 'done')))).toEqual([
      true,
      true,
      false,
      false,
    ])
    expect(proposalsWriting(noProposals)).toBe(false)
  })
})

describe('pausing the feed while cards are edited', () => {
  it('reads again only when the last card lets go', async () => {
    let reads = 0
    const feed = createDraftFeed({
      projectId: 'p1',
      timers: { set: () => 1, clear: () => {} },
      visibility: { isHidden: () => false, subscribe: () => () => {} },
      source: {
        listDrafts: async () => {
          reads += 1
          return []
        },
      },
    })
    feed.start()
    await settle()
    expect(reads).toBe(1)
    const first = feed.pause()
    const second = feed.pause()
    feed.refresh()
    await settle()
    expect(reads).toBe(1)
    first()
    first() // letting go twice counts once
    await settle()
    expect(reads).toBe(1)
    second()
    await settle()
    expect(reads).toBe(2)
    feed.stop()
  })
})
