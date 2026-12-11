import { describe, expect, it } from 'vitest'
import { projects } from '../projects'
import { createInitialState, createSummaryActions, reducer } from './demoStore'
import { readOutput } from './demoOutputs'
import type { AppState } from './types'

const home = projects[0]

function demoAs(viewer: string, state: AppState = createInitialState()) {
  const latest = { current: reducer(state, { type: 'viewAs', id: viewer }) }
  const waiting: (() => void)[] = []
  const actions = createSummaryActions(
    latest,
    () => {},
    (run) => void waiting.push(run),
  )
  return { latest, actions, finish: () => waiting.splice(0).forEach((run) => run()) }
}

describe('the demo’s Summary Editor', () => {
  it('leaves what owners see alone until Burak approves, then saves his wording', async () => {
    const demo = demoAs('burak')
    const before = readOutput(demo.latest.current, home.id, 'ideaSnapshot')
    await demo.actions.askSummaryEditor(home.id, 'ideaSnapshot')
    demo.finish()
    const [draft] = await demo.actions.listOutputDrafts(home.id)
    expect(readOutput(demo.latest.current, home.id, 'ideaSnapshot')).toEqual(before)

    await demo.actions.approveOutputDraft(home.id, draft.id, { text: { en: 'Edited', tr: 'Düzenlendi' } })

    expect(readOutput(demo.latest.current, home.id, 'ideaSnapshot')?.content.text.en).toBe('Edited')
    expect(await demo.actions.listOutputDrafts(home.id)).toEqual([])
  })

  it('refuses an owner', async () => {
    const owner = home.participants.find((participant) => participant.role === 'owner')!
    const demo = demoAs(owner.id)
    await expect(demo.actions.listOutputDrafts(home.id)).rejects.toMatchObject({ status: 403 })
    await expect(demo.actions.askSummaryEditor(home.id, 'ideaSnapshot')).rejects.toMatchObject({ status: 403 })
  })
})
