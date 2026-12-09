import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { projects } from '../projects'
import { createInitialState, createRoomActions, createSummaryActions, reducer } from './demoStore'
import type { AppState } from './types'

const home = projects[0]

// The simulated run's wait is passed in, so a test decides when the Lead "finishes".
function demoAs(viewer: string, state: AppState = createInitialState()) {
  const latest = { current: reducer(state, { type: 'viewAs', id: viewer }) }
  const waiting: (() => void)[] = []
  const actions = {
    ...createSummaryActions(
      latest,
      () => {},
      (run) => void waiting.push(run),
    ),
    ...createRoomActions(latest, () => {}),
  }
  const as = (id: string) => {
    latest.current = reducer(latest.current, { type: 'viewAs', id })
  }
  return { latest, actions, as, finishRun: () => waiting.splice(0).forEach((run) => run()) }
}

async function refusal(run: Promise<unknown>): Promise<ApiError> {
  try {
    await run
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

const seededId = async (demo: ReturnType<typeof demoAs>) => (await demo.actions.listProposals(home.id)).proposals[0].id

describe('the demo’s summary suggestions as the API would give them', () => {
  it('lists the seeded suggestion with its source message as written and its translation', async () => {
    const { proposals, run } = await demoAs('burak').actions.listProposals(home.id)
    expect(run).toBeNull()
    expect(proposals).toHaveLength(1)
    const [reword] = proposals
    expect(reword).toMatchObject({ action: 'reword', group: 'open', statementId: 'order-ahead', stale: false })
    expect(reword.statementText?.en).toBe('Meals are ordered a day ahead.')
    expect(reword.sources).toEqual([
      expect.objectContaining({
        messageId: 'seed-9',
        authorName: 'Elif Yıldız',
        authorRole: 'owner',
        language: 'tr',
        text: 'Bence yemekler bir gün önceden sipariş edilmeli, böylece kimse boşuna yemek pişirmez.',
        translation: 'I think meals should be ordered a day ahead, so nobody cooks food for nothing.',
      }),
    ])
  })

  it('refuses an owner, and an owner’s view holds no suggestion and no source', async () => {
    const demo = demoAs('elif')
    expect((await refusal(demo.actions.listProposals(home.id))).status).toBe(403)
    expect((await refusal(demo.actions.askForProposals(home.id))).status).toBe(403)
    expect((await refusal(demo.actions.approveProposal(home.id, 'seed-q4'))).status).toBe(403)
    expect((await refusal(demo.actions.rejectProposal(home.id, 'seed-q4'))).status).toBe(403)
    const summary = await demo.actions.loadSummary(home.id)
    expect(summary.every((statement) => !('sources' in statement))).toBe(true)
    // Even the room an owner reads holds nothing of the queue.
    expect(JSON.stringify(await demo.actions.loadSummary(home.id))).not.toMatch(/seed-q4|seed-q5|boşuna/)
  })

  it('refuses a project that does not exist', async () => {
    expect((await refusal(demoAs('burak').actions.listProposals('nope'))).status).toBe(404)
  })

  it('shows sources under a statement to Burak only', async () => {
    const asBurak = await demoAs('burak').actions.loadSummary(home.id)
    expect(asBurak.find((s) => s.id === 'cook-chooses')?.sources?.map((s) => s.messageId)).toEqual(['seed-5'])
    expect(asBurak.find((s) => s.id === 'small-portions')?.sources).toEqual([])
  })
})

describe('asking in the demo', () => {
  it('writes a run, closes the waiting suggestion and then finds the scripted one', async () => {
    const demo = demoAs('burak')
    await demo.actions.askForProposals(home.id)
    const writing = await demo.actions.listProposals(home.id)
    expect(writing.run).toMatchObject({ state: 'drafting', conversationNumber: 1 })
    expect(writing.proposals).toEqual([])
    demo.finishRun()
    const done = await demo.actions.listProposals(home.id)
    expect(done.run?.state).toBe('done')
    expect(done.proposals.map((p) => [p.action, p.statementId, p.sources.map((s) => s.messageId)])).toEqual([
      ['reword', 'how-ordered', ['seed-10']],
    ])
  })

  it('refuses a second ask while a run is being written, and finds nothing once the script is used', async () => {
    const demo = demoAs('burak')
    await demo.actions.askForProposals(home.id)
    expect((await refusal(demo.actions.askForProposals(home.id))).code).toBe('run_in_progress')
    demo.finishRun()
    await demo.actions.askForProposals(home.id)
    demo.finishRun()
    await demo.actions.askForProposals(home.id)
    demo.finishRun()
    const last = await demo.actions.listProposals(home.id)
    expect(last.run?.state).toBe('done')
    expect(last.proposals).toEqual([])
  })

  it('works in every AI mode, Off included, and when the conversation is finished', async () => {
    const demo = demoAs('burak')
    await demo.actions.setAiMode(home.id, 1, 'off')
    await demo.actions.finishConversation(home.id)
    await demo.actions.askForProposals(home.id)
    expect((await demo.actions.listProposals(home.id)).run?.conversationNumber).toBe(1)
  })

  it('refuses a project with no conversation', async () => {
    const state = createInitialState()
    const bare = { ...state, rooms: { ...state.rooms, [home.id]: { ...state.rooms[home.id], conversations: [] } } }
    expect((await refusal(demoAs('burak', bare).actions.askForProposals(home.id))).code).toBe('no_conversation')
  })
})

describe('deciding in the demo', () => {
  it('approves a reword as written: a new version, the answers kept, never confirmed, the source added', async () => {
    const demo = demoAs('burak')
    const approved = await demo.actions.approveProposal(home.id, await seededId(demo))
    expect(approved).toMatchObject({ id: 'order-ahead', group: 'open', version: 2, confirmedAt: null })
    expect(approved.text.en).toMatch(/^Are meals always ordered a day ahead/)
    expect(approved.sources?.map((s) => s.messageId)).toEqual(['seed-9'])
    expect(approved.saidBy.map((p) => p.id)).toEqual(['elif'])
    // Both owners’ earlier answers stay, marked as given to the earlier words.
    expect(approved.reactions.map((r) => r.earlierText?.en)).toEqual([
      'Meals are ordered a day ahead.',
      'Meals are ordered a day ahead.',
    ])
    expect((await demo.actions.listProposals(home.id)).proposals).toEqual([])
  })

  it('approves with Burak’s own words and the other kind, and can approve one that is stale', async () => {
    const demo = demoAs('burak')
    const approved = await demo.actions.approveProposal(home.id, await seededId(demo), {
      text: { en: 'Do meals have to be ordered ahead?', tr: 'Yemekler önceden sipariş edilmek zorunda mı?' },
      group: 'early',
    })
    expect(approved).toMatchObject({ group: 'early', version: 2, text: { en: 'Do meals have to be ordered ahead?' } })
  })

  it('adds a new statement from an add suggestion, as an early or open one and never confirmed', async () => {
    const demo = demoAs('burak')
    const state = demo.latest.current
    const room = state.rooms[home.id]
    demo.latest.current = {
      ...state,
      rooms: {
        ...state.rooms,
        [home.id]: {
          ...room,
          queue: [
            {
              id: 'add1',
              kind: 'statement',
              group: 'early',
              text: { en: 'Cooks may sell on weekends.', tr: 'Yemek yapanlar hafta sonu satabilir.' },
              messageIds: ['seed-5'],
            },
          ],
        },
      },
    }
    const { proposals } = await demo.actions.listProposals(home.id)
    expect(proposals[0]).toMatchObject({ action: 'add', statementId: null, statementText: null })
    const added = await demo.actions.approveProposal(home.id, 'add1')
    expect(added).toMatchObject({ group: 'early', version: 1, confirmedAt: null, source: 'discussion' })
    expect(added.saidBy.map((p) => p.id)).toEqual(['tom'])
    expect(added.sources?.map((s) => s.messageId)).toEqual(['seed-5'])
    expect((await demo.actions.loadSummary(home.id)).filter((s) => s.group === 'confirmed')).toEqual([])
  })

  it('refuses text that is missing in a language, too long, or a group that is not early or open', async () => {
    const demo = demoAs('burak')
    const id = await seededId(demo)
    expect((await refusal(demo.actions.approveProposal(home.id, id, { text: { en: 'x', tr: ' ' } }))).code).toBe(
      'text_required',
    )
    expect(
      (await refusal(demo.actions.approveProposal(home.id, id, { text: { en: 'x'.repeat(1001), tr: 'y' } }))).code,
    ).toBe('text_too_long')
    expect(
      (await refusal(demo.actions.approveProposal(home.id, id, { group: 'confirmed' as unknown as 'early' }))).code,
    ).toBe('invalid_request')
    // Nothing was decided by those refusals.
    expect((await demo.actions.listProposals(home.id)).proposals).toHaveLength(1)
  })

  it('drops a suggestion for a statement that was removed, so nothing counts what cannot be shown', async () => {
    const demo = demoAs('burak')
    const id = await seededId(demo)
    await demo.actions.removeStatement(home.id, 'order-ahead')
    expect((await demo.actions.listProposals(home.id)).proposals).toEqual([])
    expect(demo.latest.current.rooms[home.id].queue.some((item) => item.kind === 'statement')).toBe(false)
    expect((await refusal(demo.actions.approveProposal(home.id, id))).code).toBe('not_ready')
  })

  it('finds the scripted suggestion even after its statement was edited earlier', async () => {
    const demo = demoAs('burak')
    await demo.actions.editStatement(home.id, 'how-ordered', {
      text: { en: 'How does a neighbour ask?', tr: 'Komşu nasıl istiyor?' },
      source: 'discussion',
    })
    await demo.actions.askForProposals(home.id)
    demo.finishRun()
    const [found] = (await demo.actions.listProposals(home.id)).proposals
    expect((await demo.actions.approveProposal(home.id, found.id)).id).toBe('how-ordered')
  })

  it('refuses a reword when the statement changed or was confirmed since it was written', async () => {
    const edit = (demo: ReturnType<typeof demoAs>) =>
      demo.actions.editStatement(home.id, 'order-ahead', {
        text: { en: 'Meals are ordered ahead.', tr: 'Yemekler önceden sipariş ediliyor.' },
        source: 'discussion',
      })
    for (const change of [edit, (d: ReturnType<typeof demoAs>) => d.actions.confirmStatement(home.id, 'order-ahead')]) {
      const demo = demoAs('burak')
      const id = await seededId(demo)
      await change(demo)
      expect((await refusal(demo.actions.approveProposal(home.id, id))).code).toBe('statement_changed')
    }
  })

  it('rejects a suggestion, and refuses to decide twice or on one a new run closed', async () => {
    const demo = demoAs('burak')
    const id = await seededId(demo)
    await demo.actions.rejectProposal(home.id, id)
    expect((await demo.actions.listProposals(home.id)).proposals).toEqual([])
    expect((await refusal(demo.actions.rejectProposal(home.id, id))).code).toBe('not_ready')
    expect((await refusal(demo.actions.approveProposal(home.id, id))).code).toBe('not_ready')

    const other = demoAs('burak')
    const closed = await seededId(other)
    await other.actions.askForProposals(home.id)
    expect((await refusal(other.actions.approveProposal(home.id, closed))).code).toBe('not_ready')
  })
})
