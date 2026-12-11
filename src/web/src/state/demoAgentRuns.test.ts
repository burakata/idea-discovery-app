import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { projects } from '../projects'
import { createDraftActions, createInitialState, createRoomActions, createSummaryActions, reducer } from './demoStore'
import type { AppState } from './types'

const home = projects[0]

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
    ...createDraftActions(latest, () => {}),
  }
  return { latest, actions, finish: () => waiting.splice(0).forEach((run) => run()) }
}

async function refusal(run: Promise<unknown>): Promise<ApiError> {
  try {
    await run
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

describe('the demo’s specialists as the API would give them', () => {
  it('lists the seeded review with its cited message as written', async () => {
    const [run] = await demoAs('burak').actions.listAgentRuns(home.id)
    expect(run).toMatchObject({ role: 'clarity_reviewer', state: 'done', askedBy: 'consultant', conversationNumber: 1 })
    expect(run.sources).toEqual([expect.objectContaining({ number: 9, writer: 'Elif Yıldız', role: 'owner' })])
  })

  it('asks, shows the run working, then finishes it with a result that cites real messages', async () => {
    const demo = demoAs('burak')
    await demo.actions.askSpecialist(home.id, 'domain_specialist', '  how neighbours pay  ')
    const [working] = await demo.actions.listAgentRuns(home.id)
    expect(working).toMatchObject({ role: 'domain_specialist', state: 'drafting', purpose: 'how neighbours pay', result: null })

    demo.finish()
    const [done] = await demo.actions.listAgentRuns(home.id)
    expect(done.state).toBe('done')
    expect(done.result?.role).toBe('domain_specialist')

    await demo.actions.askSpecialist(home.id, 'clarity_reviewer')
    demo.finish()
    const reviewer = (await demo.actions.listAgentRuns(home.id))[0]
    expect(reviewer.result?.role).toBe('clarity_reviewer')
    expect(reviewer.sources.length).toBeGreaterThan(0)
  })

  it('refuses a missing topic, a topic for the reviewer, and a second open run of one role', async () => {
    const demo = demoAs('burak')
    expect((await refusal(demo.actions.askSpecialist(home.id, 'domain_specialist', '   '))).code).toBe('invalid')
    expect((await refusal(demo.actions.askSpecialist(home.id, 'clarity_reviewer', 'a topic'))).code).toBe('invalid')
    await demo.actions.askSpecialist(home.id, 'clarity_reviewer')
    expect((await refusal(demo.actions.askSpecialist(home.id, 'clarity_reviewer'))).code).toBe('run_in_progress')
  })

  it('refuses owners, both to ask and to read', async () => {
    const demo = demoAs('elif')
    expect((await refusal(demo.actions.listAgentRuns(home.id))).status).toBe(403)
    expect((await refusal(demo.actions.askSpecialist(home.id, 'clarity_reviewer'))).status).toBe(403)
  })

  it('sends a suggested question to the queue as a draft that waits for Burak, once', async () => {
    const demo = demoAs('burak')
    const [seeded] = await demo.actions.listAgentRuns(home.id)
    // The seeded scripted draft is already waiting.
    expect((await refusal(demo.actions.sendRunToQueue(home.id, seeded.id))).code).toBe('draft_open')
    await demo.actions.rejectDraft(home.id, 'seed-q1')

    await demo.actions.sendRunToQueue(home.id, seeded.id)
    const [draft] = await demo.actions.listDrafts(home.id)
    expect(draft).toMatchObject({ state: 'ready', trigger: 'specialist', language: 'en' })
    expect(draft.text).toBe(seeded.result?.role === 'clarity_reviewer' ? seeded.result.nextAction.text : '')
    expect((await refusal(demo.actions.sendRunToQueue(home.id, seeded.id))).code).toBe('draft_open')
  })

  it('refuses to send in Off, after the discussion finished, and a run that does not exist', async () => {
    const off = demoAs('burak')
    await off.actions.rejectDraft(home.id, 'seed-q1')
    await off.actions.setAiMode(home.id, 1, 'off')
    const [seeded] = await off.actions.listAgentRuns(home.id)
    expect((await refusal(off.actions.sendRunToQueue(home.id, seeded.id))).code).toBe('ai_off')

    const finished = demoAs('burak')
    await finished.actions.finishConversation(home.id)
    expect((await refusal(finished.actions.sendRunToQueue(home.id, seeded.id))).code).toBe('not_active')

    const empty = demoAs('burak')
    await empty.actions.rejectDraft(home.id, 'seed-q1')
    expect((await refusal(empty.actions.sendRunToQueue(home.id, 'nope'))).status).toBe(404)
  })

  it('refuses a result whose next action is none with nothing_to_send', async () => {
    const state = createInitialState()
    const room = state.rooms[home.id]
    const [seeded] = room.agentRuns
    const result = seeded.result
    if (result?.role !== 'clarity_reviewer') throw new Error('the seeded run is a review')
    const quiet = {
      ...state,
      rooms: {
        ...state.rooms,
        [home.id]: {
          ...room,
          queue: room.queue.filter((item) => item.kind !== 'message'),
          agentRuns: [
            { ...seeded, result: { ...result, nextAction: { kind: 'none' as const, text: null, language: null, when: 'later' as const } } },
          ],
        },
      },
    }
    const demo = demoAs('burak', quiet)
    expect((await refusal(demo.actions.sendRunToQueue(home.id, seeded.id))).code).toBe('nothing_to_send')
  })
})
