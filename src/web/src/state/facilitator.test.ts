import { describe, expect, it } from 'vitest'
import { toAgentRun } from '../api/agentRuns'
import { ApiError } from '../api/client'
import { toDraft } from '../api/drafts'
import { projects } from '../projects'
import { createDraftActions, createInitialState, createRoomActions, createSummaryActions, reducer } from './demoStore'
import { isLeadCommand, isReviewerFocus, splitPurpose } from './facilitator'

const home = projects[0]

function demoAs(viewer: string) {
  const latest = { current: reducer(createInitialState(), { type: 'viewAs', id: viewer }) }
  const waiting: (() => void)[] = []
  return {
    latest,
    finish: () => waiting.splice(0).forEach((run) => run()),
    ...createSummaryActions(latest, () => {}, (run) => void waiting.push(run)),
    ...createRoomActions(latest, () => {}),
    ...createDraftActions(latest, () => {}),
  }
}

async function refusal(run: Promise<unknown>): Promise<ApiError> {
  try {
    await run
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

describe('the facilitator keys', () => {
  it('knows the four Lead commands and the three reviewer focuses, and nothing else', () => {
    expect(['clarify', 'real-example', 'pause-questions', 'correct'].every(isLeadCommand)).toBe(true)
    expect(['find-gaps', 'check-agreement', 'review-pacing'].some(isLeadCommand)).toBe(false)
    expect(['find-gaps', 'check-agreement', 'review-pacing'].every(isReviewerFocus)).toBe(true)
    expect(isReviewerFocus('clarify')).toBe(false)
  })

  it('reads the reviewer’s focus out of the purpose, and leaves a topic alone', () => {
    expect(splitPurpose('clarity_reviewer', 'find-gaps')).toEqual({ purpose: null, focus: 'find-gaps' })
    expect(splitPurpose('domain_specialist', 'find-gaps')).toEqual({ purpose: 'find-gaps', focus: null })
    expect(splitPurpose('clarity_reviewer', null)).toEqual({ purpose: null, focus: null })
  })
})

describe('what the API sends', () => {
  it('keeps a known command on a draft and drops an unknown one', () => {
    const row = { id: 'd1', state: 'ready', text: 'Hello', language: 'en', trigger: 'consultant', createdAt: '' }
    expect(toDraft({ ...row, command: 'clarify' })?.command).toBe('clarify')
    expect(toDraft({ ...row, command: 'find-gaps' })?.command ?? null).toBeNull()
    expect(toDraft(row)?.command ?? null).toBeNull()
  })

  it('shows a reviewer run’s focus as a focus, not a topic', () => {
    const row = { id: 'r1', role: 'clarity_reviewer', trigger: 'consultant', state: 'queued', purpose: 'check-agreement' }
    expect(toAgentRun(row)).toMatchObject({ focus: 'check-agreement', purpose: null })
  })
})

describe('the demo’s facilitator controls', () => {
  it('asks with a command, labels the draft with it, and keeps it on a redraft', async () => {
    const demo = demoAs('burak')
    const [scripted] = await demo.listDrafts(home.id)
    await demo.rejectDraft(home.id, scripted.id)

    await demo.askLead(home.id, 1, 'real-example')
    const [asked] = await demo.listDrafts(home.id)
    expect(asked).toMatchObject({ state: 'ready', trigger: 'consultant', command: 'real-example' })

    await demo.redraftDraft(home.id, asked.id)
    expect((await demo.listDrafts(home.id))[0].command).toBe('real-example')
    // Nothing reached the owners.
    const texts = (await demo.readMessages(home.id, 1)).messages.map((message) => message.text)
    expect(texts).not.toContain(asked.text)
  })

  it('refuses an owner the command, the focus and the switch, and changes nothing', async () => {
    const demo = demoAs('elif')
    expect((await refusal(demo.askLead(home.id, 1, 'clarify'))).status).toBe(403)
    expect((await refusal(demo.askSpecialist(home.id, 'clarity_reviewer', undefined, 'find-gaps'))).status).toBe(403)
    expect((await refusal(demo.setStayHighLevel(home.id, 1, true))).status).toBe(403)
    expect((await demo.listConversations(home.id))[0].stayHighLevel).toBeUndefined()
  })

  it('runs the reviewer with a focus, and refuses a focus on the Domain Specialist or an unknown one', async () => {
    const demo = demoAs('burak')
    await demo.askSpecialist(home.id, 'clarity_reviewer', undefined, 'review-pacing')
    expect((await demo.listAgentRuns(home.id))[0]).toMatchObject({ focus: 'review-pacing', purpose: null })
    demo.finish()

    expect((await refusal(demo.askSpecialist(home.id, 'domain_specialist', 'pallets', 'find-gaps'))).code).toBe('invalid')
    expect((await refusal(demo.askSpecialist(home.id, 'clarity_reviewer', undefined, 'clarify' as never))).code).toBe('invalid')
  })

  it('turns stay high-level on and off for Burak only', async () => {
    const demo = demoAs('burak')
    expect((await demo.listConversations(home.id))[0].stayHighLevel).toBe(false)
    await demo.setStayHighLevel(home.id, 1, true)
    expect((await demo.listConversations(home.id))[0].stayHighLevel).toBe(true)
    await demo.setStayHighLevel(home.id, 1, false)
    expect((await demo.listConversations(home.id))[0].stayHighLevel).toBe(false)
    expect((await refusal(demo.setStayHighLevel(home.id, 9, true))).status).toBe(404)
  })
})
