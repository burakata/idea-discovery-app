import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { toDraft } from '../api/drafts'
import { toConversations } from '../api/room'
import { projects } from '../projects'
import { consultant } from '../strings/consultant'
import { isOff, needsOffConfirm, showsPausedLine, switchMode } from './aiMode'
import { createApiSession } from './apiSession'
import type { ConversationSummary, Draft } from './context'
import { createDraftActions, createInitialState, createRoomActions, reducer } from './demoStore'
import { mentionsLead } from './demoRoom'
import { hasOpenDraft, newestDraft, postedDrafts, queueView, waitingCount } from './draftRules'
import { sameConversations } from './roomSync'
import type { AppState } from './types'

const home = projects[0]
const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

const conv = (extra: Partial<ConversationSummary> = {}): ConversationSummary => ({
  number: 1,
  state: 'active',
  startedAt: '2026-12-01T10:00:00Z',
  finishedAt: null,
  ...extra,
})

describe('the AI mode from the API', () => {
  it('reads Burak’s mode and the paused flag, and nothing for an owner', () => {
    expect(toConversations([{ ...conv(), aiMode: 'automatic', aiPaused: false }])[0]).toMatchObject({ aiMode: 'automatic' })
    const owner = toConversations([{ ...conv(), aiPaused: true }])[0]
    expect(owner.aiPaused).toBe(true)
    expect('aiMode' in owner).toBe(false)
    expect('aiMode' in toConversations([{ ...conv(), aiMode: 'sneaky' }])[0]).toBe(false)
  })

  it('sends the mode to Burak’s route, and maps ai_off and invalid_mode to Burak’s lines', async () => {
    const calls: { url: string; method: string; body: string | null }[] = []
    let answer: Response = json({ number: 2, aiMode: 'off' })
    const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      if (url === '/api/auth/csrf') return json({ token: 'T' })
      if (url === '/api/auth/me') return json({ id: 'b', displayName: 'Burak', uiLanguage: 'en', isConsultant: true })
      if (url === '/api/projects') return json([])
      calls.push({ url, method: init?.method ?? 'GET', body: typeof init?.body === 'string' ? init.body : null })
      return answer
    }) as typeof fetch
    const session = createApiSession({ fetch: send, storage: { getItem: () => null, setItem: () => {} } })
    await session.start()
    await session.setAiMode('p1', 2, 'off')
    expect(calls).toEqual([
      { url: '/api/consultant/projects/p1/conversations/2/ai-mode', method: 'POST', body: '{"mode":"off"}' },
    ])
    answer = json({ error: 'conversation_not_active' }, 409)
    const refused = await session.setAiMode('p1', 2, 'review').catch((failure) => failure as ApiError)
    expect((refused as ApiError).consultantKey).toBe('conversationNotActive')
    expect(new ApiError(409, 'ai_off').consultantKey).toBe('aiOff')
    expect(consultant.errors.aiOff).toBeTruthy()
    expect(new ApiError(400, 'invalid_mode').consultantKey).toBe('invalidRequest')
  })

  it('reads published and mention drafts', () => {
    const row = { id: 'd', state: 'published', trigger: 'mention', text: 'Hi', language: 'en', answersMessageId: 'm1' }
    expect(toDraft(row)).toMatchObject({ state: 'published', trigger: 'mention' })
  })
})

describe('the switch and the lines around it', () => {
  it('shows Burak’s switch for the active conversation only', () => {
    const burak = { isConsultant: true }
    expect(switchMode(burak, conv({ aiMode: 'review' }))).toBe('review')
    expect(switchMode(burak, conv({ aiMode: 'review', state: 'finished' }))).toBeNull()
    expect(switchMode({ isConsultant: false }, conv({ aiMode: 'review' }))).toBeNull()
    expect(switchMode(burak, undefined)).toBeNull()
  })

  it('says paused to owners only, and only where they can write', () => {
    const owner = { isConsultant: false }
    expect(showsPausedLine(owner, conv({ aiPaused: true }), true)).toBe(true)
    expect(showsPausedLine(owner, conv({ aiPaused: true }), false)).toBe(false)
    expect(showsPausedLine(owner, conv(), true)).toBe(false)
    expect(showsPausedLine({ isConsultant: true }, conv({ aiPaused: true }), true)).toBe(false)
    expect(isOff(conv({ aiMode: 'off' }))).toBe(true)
    expect(isOff(conv({ aiPaused: true }))).toBe(true)
    expect(isOff(conv({ aiMode: 'review' }))).toBe(false)
    expect(isOff(undefined)).toBe(false)
  })

  it('asks before Off only when a draft waits', () => {
    expect(needsOffConfirm('off', 'review', true)).toBe(true)
    expect(needsOffConfirm('off', 'review', false)).toBe(false)
    expect(needsOffConfirm('automatic', 'review', true)).toBe(false)
  })

  it('reloads the room when only the mode changed', () => {
    expect(sameConversations([conv({ aiMode: 'review' })], [conv({ aiMode: 'off' })])).toBe(false)
    expect(sameConversations([conv()], [conv({ aiPaused: true })])).toBe(false)
  })
})

describe('the queue with posted drafts', () => {
  const draft = (id: string, state: Draft['state']): Draft => ({
    id,
    conversationNumber: 1,
    state,
    text: 't',
    language: 'en',
    trigger: 'owner_message',
    answersMessageId: null,
    stale: false,
    failureReason: null,
    translation: null,
    createdAt: '',
  })

  it('never lets a posted draft hide one that waits, or add to the count', () => {
    const list = [draft('p', 'published'), draft('r', 'ready')]
    expect(newestDraft(list)?.id).toBe('r')
    expect(waitingCount(list)).toBe(1)
    expect(waitingCount([draft('p', 'published')])).toBe(0)
    expect(postedDrafts(list).map((entry) => entry.id)).toEqual(['p'])
    expect(queueView(list[0])).toBe('published')
    expect(hasOpenDraft(list)).toBe(true)
    expect(hasOpenDraft([draft('p', 'published')])).toBe(false)
  })
})

describe('@Lead', () => {
  it('is a word in any case, and no other name calls it', () => {
    expect(mentionsLead('@Lead what next?')).toBe(true)
    expect(mentionsLead('hi @lead!')).toBe(true)
    expect(mentionsLead('@LEAD')).toBe(true)
    expect(mentionsLead('@Clarity Reviewer help')).toBe(false)
    expect(mentionsLead('@leader')).toBe(false)
    expect(mentionsLead('mail@lead.com')).toBe(false)
  })
})

function demoAs(viewer: string, state: AppState = createInitialState()) {
  const latest = { current: reducer(state, { type: 'viewAs', id: viewer }) }
  const dispatch = () => {}
  const later: (() => void)[] = []
  return {
    latest,
    drafts: createDraftActions(latest, dispatch),
    room: createRoomActions(latest, dispatch, (run) => later.push(run)),
    runLater: () => later.splice(0).forEach((run) => run()),
    as(id: string) {
      latest.current = reducer(latest.current, { type: 'viewAs', id })
    },
  }
}

const queued = (demo: ReturnType<typeof demoAs>) =>
  demo.latest.current.rooms[home.id].queue.filter((item) => item.kind === 'message')
const texts = async (demo: ReturnType<typeof demoAs>) =>
  (await demo.room.readMessages(home.id, 1)).messages.map((message) => message.text)
const refusal = async (run: Promise<unknown>) => {
  try {
    await run
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

describe('the demo’s AI modes', () => {
  it('starts in Review, tells Burak the mode and an owner only whether it is paused', async () => {
    const demo = demoAs('burak')
    expect((await demo.room.listConversations(home.id))[0]).toMatchObject({ aiMode: 'review' })
    await demo.room.setAiMode(home.id, 1, 'off')
    demo.as('elif')
    const seen = (await demo.room.listConversations(home.id))[0]
    expect(seen.aiPaused).toBe(true)
    expect('aiMode' in seen).toBe(false)
  })

  it('refuses an owner, an unknown mode and a finished conversation', async () => {
    const demo = demoAs('elif')
    expect((await refusal(demo.room.setAiMode(home.id, 1, 'off'))).status).toBe(403)
    demo.as('burak')
    expect((await refusal(demo.room.setAiMode(home.id, 1, 'sneaky' as never))).code).toBe('invalid_mode')
    await demo.room.finishConversation(home.id)
    expect((await refusal(demo.room.setAiMode(home.id, 1, 'off'))).code).toBe('conversation_not_active')
  })

  it('Review: an owner’s message makes a draft; Off makes none, closes the waiting one and refuses ask, approve and redraft', async () => {
    const demo = demoAs('burak')
    const [waiting] = await demo.drafts.listDrafts(home.id)
    await demo.room.setAiMode(home.id, 1, 'off')
    expect(queued(demo)).toHaveLength(0)
    expect((await refusal(demo.drafts.askLead(home.id, 1))).code).toBe('ai_off')
    expect((await refusal(demo.drafts.approveDraft(home.id, waiting.id))).status).toBe(409)
    demo.as('tom')
    await demo.room.postMessage(home.id, 1, 'We deliver on Tuesdays')
    expect(queued(demo)).toHaveLength(0)
    demo.runLater()
    const page = await demo.room.readMessages(home.id, 1)
    expect(page.messages.at(-1)?.text).toBe('We deliver on Tuesdays')
    expect(page.messages.at(-1)?.authorRole).not.toBe('assistant')
    demo.as('burak')
    await demo.room.setAiMode(home.id, 1, 'review')
    demo.as('tom')
    await demo.room.postMessage(home.id, 1, 'And Fridays')
    expect(queued(demo)).toHaveLength(1)
  })

  it('refuses approving and redrafting in Off with ai_off', async () => {
    const demo = demoAs('burak')
    const [waiting] = await demo.drafts.listDrafts(home.id)
    // Switch off without the reducer closing the draft, as a stale screen would find it.
    const room = demo.latest.current.rooms[home.id]
    demo.latest.current = {
      ...demo.latest.current,
      rooms: { ...demo.latest.current.rooms, [home.id]: { ...room, conversations: [{ ...room.conversations[0], aiMode: 'off' }] } },
    }
    expect((await refusal(demo.drafts.approveDraft(home.id, waiting.id))).code).toBe('ai_off')
    expect((await refusal(demo.drafts.redraftDraft(home.id, waiting.id))).code).toBe('ai_off')
  })

  it('Automatic: a scripted reply is posted after the wait, shows as a posted draft, and makes no draft', async () => {
    const demo = demoAs('burak')
    await demo.room.setAiMode(home.id, 1, 'automatic')
    const before = await texts(demo)
    const draftsBefore = queued(demo).length
    demo.as('tom')
    await demo.room.postMessage(home.id, 1, 'Something new')
    expect(queued(demo)).toHaveLength(draftsBefore)
    expect(await texts(demo)).toHaveLength(before.length + 1)
    demo.runLater()
    const after = await demo.room.readMessages(home.id, 1)
    expect(after.messages.at(-1)?.authorRole).toBe('assistant')
    demo.as('burak')
    const list = await demo.drafts.listDrafts(home.id)
    expect(list.find((draft) => draft.state === 'published')).toMatchObject({ trigger: 'owner_message' })
    expect(newestDraft(list)?.state).toBe('ready')
    expect(queued(demo)).toHaveLength(draftsBefore)
  })

  it('Automatic: switching to Off before the wait ends stops the reply', async () => {
    const demo = demoAs('burak')
    await demo.room.setAiMode(home.id, 1, 'automatic')
    demo.as('tom')
    await demo.room.postMessage(home.id, 1, 'Hello again')
    demo.as('burak')
    await demo.room.setAiMode(home.id, 1, 'off')
    const count = (await texts(demo)).length
    demo.runLater()
    expect(await texts(demo)).toHaveLength(count)
  })

  it('@Lead from Burak: Review gives a draft marked as a mention; Automatic posts; Off does nothing', async () => {
    const demo = demoAs('burak')
    await demo.room.setAiMode(home.id, 1, 'off')
    await demo.room.postMessage(home.id, 1, '@Lead any thoughts?')
    expect(queued(demo)).toHaveLength(0)
    await demo.room.setAiMode(home.id, 1, 'review')
    await demo.room.postMessage(home.id, 1, '@Lead any thoughts?')
    const [draft] = await demo.drafts.listDrafts(home.id)
    expect(draft).toMatchObject({ trigger: 'mention', state: 'ready' })
    await demo.room.setAiMode(home.id, 1, 'automatic')
    await demo.room.postMessage(home.id, 1, 'No call here')
    demo.runLater()
    expect(demo.latest.current.rooms[home.id].posted).toHaveLength(0)
    await demo.room.postMessage(home.id, 1, '@lead please')
    demo.runLater()
    expect(demo.latest.current.rooms[home.id].posted).toMatchObject([{ mention: true }])
  })
})
