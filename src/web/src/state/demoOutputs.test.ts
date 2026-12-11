import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { LANGS } from '../languages'
import { projects } from '../projects'
import type { JobFlowContent, SimilarBusinessesContent } from './context'
import { readOutput, saveOutput } from './demoOutputs'
import { ideaOf, roomOf } from './demoRoom'
import { createInitialState, reducer } from './demoStore'
import type { AppState } from './types'

const home = projects[0]
const example = projects[1]
const now = new Date('2026-12-10T10:00:00Z')

const viewingAs = (id: string): AppState => reducer(createInitialState(), { type: 'viewAs', id })
const text = (value: string) => Object.fromEntries(LANGS.map((lang) => [lang, value])) as Record<(typeof LANGS)[number], string>
const flow = (what: string): JobFlowContent => ({
  steps: [{ who: text('Cook'), what: text(what), unknown: false, icon: 'send' }],
})
const cards = (how: string): SimilarBusinessesContent => ({ cards: [{ label: text('Box'), how: text(how) }] })

function refusal(run: () => unknown): ApiError {
  try {
    run()
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

describe('the demo’s versions of the idea page content', () => {
  it('seeds the sample as version 1 of each, and the idea page shows what the config says', () => {
    const state = viewingAs('burak')
    expect(readOutput(state, home.id, 'jobFlow')?.number).toBe(1)
    expect(readOutput(state, home.id, 'similarBusinesses')?.number).toBe(1)
    const room = roomOf(state, home.id)
    expect(room.content.jobFlow.map((step) => step.who)).toEqual(home.jobFlow.map((step) => step.who))
    expect(room.content.similarBusinesses).toEqual(home.similarBusinesses)
  })

  it('has nothing for a project with no content, and a project Burak creates starts empty', () => {
    expect(readOutput(viewingAs('burak'), example.id, 'jobFlow')).toBeNull()
    const draft = { title: { en: 'T', tr: 'T' }, intro: { en: 'I', tr: 'I' } }
    const created = reducer(viewingAs('burak'), { type: 'createProject', id: 'mine', draft })
    expect(readOutput(created, 'mine', 'similarBusinesses')).toBeNull()
    expect(roomOf(created, 'mine').content.jobFlow).toEqual([])
  })

  it('makes version 2 for a different save, shows it, and writes nothing for the same content', () => {
    const first = saveOutput(viewingAs('burak'), example.id, 'jobFlow', flow(' First '), now)
    expect(readOutput(first, example.id, 'jobFlow')).toMatchObject({ number: 1, createdAt: now.toISOString() })
    const again = saveOutput(first, example.id, 'jobFlow', flow('First'), now)
    expect(again).toBe(first)
    const second = saveOutput(first, example.id, 'jobFlow', flow('Second'), now)
    expect(readOutput(second, example.id, 'jobFlow')?.number).toBe(2)
    expect(second.rooms[example.id].outputs.jobFlow).toHaveLength(2)
    // Owners' idea page shows the latest, with the first one's wording gone.
    expect(roomOf(second, example.id).content.jobFlow.map((step) => step.what.en)).toEqual(['Second'])
  })

  it('shows saved similar businesses with the label as the name, and no cards as none', () => {
    const saved = saveOutput(viewingAs('burak'), example.id, 'similarBusinesses', cards('Sells boxes'), now)
    expect(roomOf(saved, example.id).content.similarBusinesses).toEqual([{ name: text('Box'), how: text('Sells boxes') }])
    const cleared = saveOutput(saved, example.id, 'similarBusinesses', { cards: [] }, now)
    expect(readOutput(cleared, example.id, 'similarBusinesses')?.number).toBe(2)
    expect(roomOf(cleared, example.id).content.similarBusinesses).toEqual([])
  })

  it('refuses content that breaks a rule with the API’s 400, and keeps nothing', () => {
    const state = viewingAs('burak')
    const nine = { steps: Array.from({ length: 9 }, () => flow('x').steps[0]) }
    const failure = refusal(() => saveOutput(state, example.id, 'jobFlow', nine, now))
    expect([failure.status, failure.code]).toEqual([400, 'invalid_request'])
    expect(refusal(() => saveOutput(state, example.id, 'similarBusinesses', cards(' '), now)).status).toBe(400)
    const httpCard = { cards: [{ ...cards('x').cards[0], url: 'http://example.com' }] }
    expect(refusal(() => saveOutput(state, example.id, 'similarBusinesses', httpCard, now)).status).toBe(400)
  })

  it('refuses an owner both ways, and a project that is not theirs as 404', () => {
    const owner = viewingAs('elif')
    expect(refusal(() => readOutput(owner, home.id, 'jobFlow')).status).toBe(403)
    expect(refusal(() => saveOutput(owner, home.id, 'jobFlow', flow('x'), now)).status).toBe(403)
    expect(refusal(() => readOutput(owner, example.id, 'jobFlow')).status).toBe(404)
  })
})

describe('still unclear on the idea page', () => {
  const openOf = (state: AppState) => roomOf(state, home.id).content.openQuestions.map((text) => text.en)

  it('lists the open statements, not the early or confirmed ones', () => {
    const state = viewingAs('burak')
    const open = state.rooms[home.id].statements.filter((statement) => statement.group === 'open')
    expect(open.length).toBeGreaterThan(0)
    expect(openOf(state)).toEqual(open.map((statement) => statement.text.en))
  })

  it('leaves out a statement Burak removed', () => {
    const state = viewingAs('burak')
    const first = state.rooms[home.id].statements.find((statement) => statement.group === 'open')!
    const removed = reducer(state, { type: 'removeStatement', roomId: home.id, statementId: first.id })
    expect(openOf(removed)).not.toContain(first.text.en)
    expect(openOf(removed)).toHaveLength(openOf(state).length - 1)
  })
})

describe('the idea page’s own read and the queue’s job-flow changes', () => {
  const proposal = (stepId: string) =>
    ({ id: 'p1', kind: 'jobFlow', stepId, who: { en: 'Who', tr: 'Kim' }, what: { en: 'What', tr: 'Ne' } }) as const

  it('reads the job flow, similar businesses, open questions and understanding in one call', () => {
    const idea = ideaOf(viewingAs('burak'), home.id)
    expect(Object.keys(idea).sort()).toEqual([
      'hasStatements',
      'jobFlow',
      'openQuestions',
      'similarBusinesses',
      'understanding',
    ])
    expect(idea.understanding).toEqual([
      {
        en: home.understanding.map((point) => point.en).join(' '),
        tr: home.understanding.map((point) => point.tr).join(' '),
      },
    ])
    expect(idea.openQuestions.length).toBeGreaterThan(0)
  })

  it('keeps a change for a step that is gone in the queue, unchanged, and a known one is approved as a new version', () => {
    const at = '2026-12-10T10:00:00.000Z'
    const withQueue = (stepId: string): AppState => {
      const state = viewingAs('burak')
      const room = state.rooms[home.id]
      return { ...state, rooms: { ...state.rooms, [home.id]: { ...room, queue: [proposal(stepId)] } } }
    }
    const stale = withQueue('no-such-step')
    const after = reducer(stale, { type: 'approve', roomId: home.id, itemId: 'p1', now: at })
    expect(after.rooms[home.id].queue).toHaveLength(1)
    expect(after.rooms[home.id].jobFlow).toEqual(stale.rooms[home.id].jobFlow)
    expect(after.rooms[home.id].outputs).toEqual(stale.rooms[home.id].outputs)

    const known = reducer(withQueue('handover'), { type: 'approve', roomId: home.id, itemId: 'p1', now: at })
    expect(known.rooms[home.id].queue).toHaveLength(0)
    expect(known.rooms[home.id].outputs.jobFlow.map((version) => version.number)).toEqual([1, 2])
    expect(known.rooms[home.id].outputs.jobFlow[1].createdAt).toBe(at)
  })
})
