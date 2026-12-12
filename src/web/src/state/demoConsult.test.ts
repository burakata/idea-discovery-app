import { describe, expect, it } from 'vitest'
import { projects } from '../projects'
import { consultFor } from './demoAgentRuns'
import { createInitialState } from './demoStore'
import type { MessageDraft } from './types'

const id = projects[0].id
const draft: MessageDraft = { id: 'q1', kind: 'message', replyTo: 'burak', lang: 'en', text: 'A question?' }

describe('the demo’s simulated consult', () => {
  it('adds a finished run the assistant asked for, only with the project’s switch on', () => {
    const state = createInitialState()
    const room = state.rooms[id]
    expect(consultFor(state, id, room, draft)).toEqual({ room, draft })

    const on = { ...state, texts: { ...state.texts, [id]: { ...state.texts[id], leadMayConsult: true } } }
    const made = consultFor(on, id, room, draft)
    const run = made.room.agentRuns.at(-1)!
    expect(run).toMatchObject({ askedBy: 'lead', role: 'clarity_reviewer', state: 'done' })
    expect(made.draft.consult).toEqual({ runId: run.id, role: 'clarity_reviewer' })
  })
})
