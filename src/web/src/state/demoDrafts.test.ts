import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { projects } from '../projects'
import { createDraftActions, createInitialState, createRoomActions, reducer } from './demoStore'
import type { AppState } from './types'

const home = projects[0]

// The demo's drafts as a screen would use them: Burak or an owner, on the state in `latest`.
function demoAs(viewer: string, state: AppState = createInitialState()) {
  const latest = { current: reducer(state, { type: 'viewAs', id: viewer }) }
  const dispatch = () => {}
  return {
    latest,
    drafts: createDraftActions(latest, dispatch),
    room: createRoomActions(latest, dispatch, (run) => run()),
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

const queued = (demo: ReturnType<typeof demoAs>) =>
  demo.latest.current.rooms[home.id].queue.filter((item) => item.kind === 'message')
const texts = async (demo: ReturnType<typeof demoAs>) =>
  (await demo.room.readMessages(home.id, 1)).messages.map((message) => message.text)

describe('the demo’s drafts', () => {
  it('lists the scripted draft as a ready one that answers Tom’s last message', async () => {
    const demo = demoAs('burak')
    const drafts = await demo.drafts.listDrafts(home.id)
    expect(drafts).toHaveLength(1)
    expect(drafts[0]).toMatchObject({ state: 'ready', trigger: 'owner_message', stale: false, conversationNumber: 1 })
    const answered = (await demo.room.readMessages(home.id, 1)).messages.find((m) => m.id === drafts[0].answersMessageId)
    expect(answered?.authorId).toBe('tom')
  })

  it('refuses an owner every draft call, and changes nothing', async () => {
    const demo = demoAs('elif')
    const before = queued(demo)
    expect((await refusal(demo.drafts.listDrafts(home.id))).status).toBe(403)
    expect((await refusal(demo.drafts.askLead(home.id, 1))).status).toBe(403)
    expect((await refusal(demo.drafts.approveDraft(home.id, before[0].id))).status).toBe(403)
    expect((await refusal(demo.drafts.rejectDraft(home.id, before[0].id))).status).toBe(403)
    expect((await refusal(demo.drafts.redraftDraft(home.id, before[0].id))).status).toBe(403)
    expect(queued(demo)).toEqual(before)
  })

  it('approves a draft as written: it becomes the assistant’s message and leaves the queue', async () => {
    const demo = demoAs('burak')
    const [draft] = await demo.drafts.listDrafts(home.id)
    await demo.drafts.approveDraft(home.id, draft.id)
    expect((await texts(demo)).at(-1)).toBe(draft.text)
    expect((await demo.room.readMessages(home.id, 1)).messages.at(-1)?.authorRole).toBe('assistant')
    expect(await demo.drafts.listDrafts(home.id)).toEqual([])
  })

  it('approves Burak’s edit instead of the written text, and nothing else is posted', async () => {
    const demo = demoAs('burak')
    const [draft] = await demo.drafts.listDrafts(home.id)
    await demo.drafts.approveDraft(home.id, draft.id, '  A better question?  ')
    const after = await texts(demo)
    expect(after.at(-1)).toBe('A better question?')
    expect(after).not.toContain(draft.text)
  })

  it('refuses an empty edit, and a second approval of the same draft', async () => {
    const demo = demoAs('burak')
    const [draft] = await demo.drafts.listDrafts(home.id)
    const empty = await refusal(demo.drafts.approveDraft(home.id, draft.id, '   '))
    expect([empty.status, empty.code]).toEqual([400, 'invalid_request'])
    expect(queued(demo)).toHaveLength(1)
    await demo.drafts.approveDraft(home.id, draft.id)
    const again = await refusal(demo.drafts.approveDraft(home.id, draft.id))
    expect([again.status, again.code]).toEqual([409, 'draft_not_ready'])
  })

  it('does not approve into a finished conversation', async () => {
    const demo = demoAs('burak')
    const [draft] = await demo.drafts.listDrafts(home.id)
    await demo.room.finishConversation(home.id)
    const refused = await refusal(demo.drafts.approveDraft(home.id, draft.id))
    expect([refused.status, refused.code]).toEqual([409, 'conversation_not_active'])
  })

  it('rejects a draft without posting it', async () => {
    const demo = demoAs('burak')
    const before = await texts(demo)
    const [draft] = await demo.drafts.listDrafts(home.id)
    await demo.drafts.rejectDraft(home.id, draft.id)
    expect(await texts(demo)).toEqual(before)
    expect(await demo.drafts.listDrafts(home.id)).toEqual([])
    expect((await refusal(demo.drafts.rejectDraft(home.id, draft.id))).code).toBe('draft_not_open')
  })

  it('asks for a draft only when none is waiting, then lists it as Burak’s own', async () => {
    const demo = demoAs('burak')
    expect((await refusal(demo.drafts.askLead(home.id, 1))).code).toBe('draft_open')
    const [seeded] = await demo.drafts.listDrafts(home.id)
    await demo.drafts.rejectDraft(home.id, seeded.id)

    await demo.drafts.askLead(home.id, 1)
    const [asked] = await demo.drafts.listDrafts(home.id)
    expect(asked).toMatchObject({ state: 'ready', trigger: 'consultant', answersMessageId: null })
    expect(asked.text).not.toBe('')
    expect((await refusal(demo.drafts.askLead(home.id, 1))).code).toBe('draft_open')
  })

  it('refuses to ask in a finished or unknown conversation', async () => {
    const demo = demoAs('burak')
    expect((await refusal(demo.drafts.askLead(home.id, 9))).status).toBe(404)
    await demo.room.finishConversation(home.id)
    expect((await refusal(demo.drafts.askLead(home.id, 1))).code).toBe('conversation_not_active')
  })

  it('redrafts: the old draft goes and a new scripted one takes its place', async () => {
    const demo = demoAs('burak')
    const [old] = await demo.drafts.listDrafts(home.id)
    await demo.drafts.redraftDraft(home.id, old.id)
    const now = await demo.drafts.listDrafts(home.id)
    expect(now).toHaveLength(1)
    expect(now[0].id).not.toBe(old.id)
    expect(now[0].text).not.toBe(old.text)
    expect((await refusal(demo.drafts.redraftDraft(home.id, old.id))).code).toBe('draft_not_redraftable')
  })

  it('says so when the scripted lines have run out, and changes nothing', async () => {
    const state = createInitialState()
    const spent = { ...state, rooms: { ...state.rooms, [home.id]: { ...state.rooms[home.id], scriptIndex: 999, queue: [] } } }
    const demo = demoAs('burak', spent)
    expect((await refusal(demo.drafts.askLead(home.id, 1))).code).toBe('demo_script_done')
    expect(queued(demo)).toEqual([])
  })
})
