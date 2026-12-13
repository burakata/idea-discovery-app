// The demo data source: seed data and a simulated sign-in, saved in local storage.
// Only the demo build includes this file (see App.tsx and store.tsx).
import { createContext, useContext, useEffect, useReducer, useRef, useState, type ReactNode } from 'react'
import { seeds, startingViewer } from '../demo/seed'
import { scriptLine } from '../demo/script'
import { projects } from '../projects'
import { burak, type Bilingual, type Project } from '../projects/types'
import { DEFAULT_LANG, isLang, LANGS, otherLang, type Lang } from '../languages'
import { ApiError } from '../api/client'
import {
  StoreContext,
  type AgentRole,
  type AiMode,
  type ConversationStage,
  type DraftableKind,
  type DraftContent,
  type InviteInput,
  type JoinInput,
  type Me,
  type NextGuideContent,
  type NoticeKey,
  type OutputContents,
  type OutputKind,
  type ProjectCard,
  type ProjectDraft,
  type ProposalEdit,
  type Store,
  type SummaryInput,
  type SummaryKind,
} from './context'
import { browserClipboard, copyLink } from './copyLink'
import * as imageRules from './demoImage'
import * as joinRules from './demoJoin'
import * as outputRules from './demoOutputs'
import * as draftingRules from './demoOutputDrafts'
import * as peopleRules from './demoPeople'
import * as roomRules from './demoRoom'
import * as agentRules from './demoAgentRuns'
import type { LeadCommand, ReviewerFocus } from './facilitator'
import * as proposalRules from './demoProposals'
import * as summaryRules from './demoSummary'
import { emptyOutputs, jobFlowFrom, similarFrom, validateOutput } from './outputRules'
import { buildQuestionOptions } from './questionRules'
import type { AppState, DemoOutputs, JobFlowProposal, Message, MessageDraft, Person, QueueItem, Room } from './types'
import { forgetUnsent } from './unsentText'

const STORAGE_KEY = 'idea-discovery-rooms-demo'
// Raise this when the saved shape or the seed changes, so old demo data is dropped.
const VERSION = 23
const AUTO_REPLY_DELAY_MS = 1500
// The demo's own consultant persona, with an example address: the notice shows a sample, not a real contact.
export const DEMO_PRIVACY_CONTACT = { name: burak.name, email: 'consultant@example.test' }
export const sampleSignInCode = '048291'

type Action =
  | { type: 'signIn'; language?: Lang }
  | { type: 'signOut' }
  | { type: 'guestLanguage'; lang: Lang }
  | { type: 'viewAs'; id: string }
  | { type: 'language'; lang: Lang }
  | { type: 'emailNotifications'; enabled: boolean }
  | { type: 'send'; roomId: string; text: string; answersOption?: string }
  // The scripted reply Automatic mode posts by itself; `mention` when it answers @Lead.
  | { type: 'autoReply'; roomId: string; replyTo: string; mention: boolean }
  // The next scripted line as a draft for Burak, written for this person's language.
  | { type: 'draftFor'; roomId: string; replyTo: string; command?: LeadCommand }
  | { type: 'stayHighLevel'; roomId: string; number: number; on: boolean }
  | { type: 'react'; roomId: string; statementId: string; version: number; kind: SummaryKind | null; correction?: string }
  // `options`: left out keeps the draft's, null makes a plain question.
  | { type: 'approve'; roomId: string; itemId: string; now: string; options?: Bilingual[] | null }
  | { type: 'reject'; roomId: string; itemId: string }
  | { type: 'editItem'; roomId: string; itemId: string; lang: Lang; text: string; what?: string }
  | { type: 'aiMode'; roomId: string; number: number; mode: AiMode }
  // The simulated run of summary suggestions: asked, then written a moment later.
  | { type: 'proposalRun'; roomId: string; now: string }
  | { type: 'proposalWrite'; roomId: string }
  | { type: 'approveProposal'; roomId: string; itemId: string; edit?: ProposalEdit }
  // The simulated specialist runs: asked, written a moment later, and sent to the queue.
  | { type: 'agentRun'; roomId: string; role: AgentRole; topic?: string; focus?: ReviewerFocus; now: string }
  | { type: 'agentRunWrite'; roomId: string; runId: string }
  | { type: 'agentToQueue'; roomId: string; runId: string }
  | { type: 'editorRun'; roomId: string; output: DraftableKind; conversation?: number; focus?: string; now: string }
  | { type: 'approveOutputDraft'; roomId: string; draftId: string; content: DraftContent; now: string }
  | { type: 'rejectOutputDraft'; roomId: string; draftId: string }
  | { type: 'confirm'; roomId: string; statementId: string; now: string }
  | { type: 'editStatement'; roomId: string; statementId: string; input: SummaryInput; now: string }
  | { type: 'removeStatement'; roomId: string; statementId: string }
  | { type: 'addStatement'; roomId: string; input: SummaryInput }
  | { type: 'saveOutput'; projectId: string; kind: OutputKind; content: OutputContents[OutputKind]; now: string }
  | { type: 'finishConversation'; roomId: string; now: string }
  | { type: 'startConversation'; roomId: string; now: string }
  | { type: 'createProject'; id: string; draft: ProjectDraft; now?: string }
  | { type: 'saveProject'; id: string; draft: ProjectDraft }
  | { type: 'setImage'; projectId: string; dataUrl: string }
  | { type: 'removeImage'; projectId: string }
  | { type: 'invite'; projectId: string; input: InviteInput; now: string }
  | { type: 'revokeInvitation'; invitationId: string }
  | { type: 'endSession'; sessionId: string; now: string }
  | { type: 'removeMember'; projectId: string; userId: string; now: string }
  | { type: 'deletePerson'; userId: string; confirmName: string; withMessages: boolean }
  | { type: 'deleteProject'; projectId: string; confirmName: string }
  | { type: 'joinOn'; projectId: string }
  | { type: 'joinOff'; projectId: string }
  | { type: 'joinRenew'; projectId: string }
  | { type: 'joinAsk'; code: string; input: JoinInput; device: string; now: string }
  | { type: 'joinApprove'; requestId: string; displayName?: string; now: string }
  | { type: 'joinReject'; requestId: string; now: string }
  | { type: 'joinClaim'; now: string }
  | { type: 'stage'; roomId: string; number: number; stage: ConversationStage }
  | { type: 'reset' }

// A sample project's config is version 1 of each output it has anything for. Content that broke a
// rule of the API would not be saved there, so it is not seeded here either.
function seededOutputs(project: Project, guide?: NextGuideContent): DemoOutputs {
  const outputs = emptyOutputs()
  const createdAt = roomRules.SAMPLE_STARTED_AT
  const flow = jobFlowFrom(project.jobFlow)
  if (flow.steps.length > 0 && Object.keys(validateOutput('jobFlow', flow)).length === 0) {
    outputs.jobFlow.push({ number: 1, content: flow, createdAt })
  }
  // The sample's points of understanding, as one paragraph.
  const snapshot = {
    text: Object.fromEntries(
      LANGS.map((lang) => [lang, project.understanding.map((point) => point[lang]).join(' ')]),
    ) as Bilingual,
  }
  if (project.understanding.length > 0 && Object.keys(validateOutput('ideaSnapshot', snapshot)).length === 0) {
    outputs.ideaSnapshot.push({ number: 1, content: snapshot, createdAt })
  }
  if (guide) outputs.nextGuide.push({ number: 1, content: guide, createdAt })
  const cards = similarFrom(project.similarBusinesses)
  if (cards.cards.length > 0 && Object.keys(validateOutput('similarBusinesses', cards)).length === 0) {
    outputs.similarBusinesses.push({ number: 1, content: cards, createdAt })
  }
  return outputs
}

export function createInitialState(): AppState {
  const people: Record<string, Person> = {}

  const rooms: Record<string, Room> = {}
  for (const project of projects) {
    for (const participant of project.participants) {
      people[participant.id] ??= {
        ...participant,
        roomId: participant.role === 'owner' ? project.id : null,
      }
    }
    const seed = seeds[project.id]
    rooms[project.id] = {
      conversations: [
        {
          number: 1,
          state: 'active',
          startedAt: roomRules.SAMPLE_STARTED_AT,
          finishedAt: null,
          aiMode: 'review',
          messages: seed?.messages ?? [],
        },
      ],
      statements: project.statements.map((statement) => ({
        id: statement.id,
        group: seed?.confirmed.includes(statement.id) ? 'confirmed' : statement.group,
        text: statement.text,
        reactions: seed?.reactions[statement.id] ?? [],
        source: 'discussion' as const,
        conversationNumber: 1,
        saidBy: [],
        version: 1,
        earlier: {},
        sources: [],
        ...seed?.statements[statement.id],
      })),
      jobFlow: project.jobFlow,
      outputs: seededOutputs(project, seed?.guide),
      queue: seed?.queue ?? [],
      suggestions: seed?.suggestions ?? [],
      proposalRun: null,
      posted: [],
      agentRuns: seed?.agentRuns ?? [],
      outputDrafts: [],
      scriptIndex: seed?.scriptIndex ?? 0,
    }
  }
  // The demo opens on the signed-out home, like the real app.
  return {
    version: VERSION,
    seq: 1,
    signedIn: false,
    guestLanguage: DEFAULT_LANG,
    viewAs: startingViewer,
    people,
    rooms,
    ...peopleRules.initialPeopleState(people),
  }
}

// Saves the demo state. False when the browser refuses (a full quota): the demo keeps
// working from memory, and nothing throws.
export function saveState(state: AppState, storage: Pick<Storage, 'setItem'> = localStorage): boolean {
  try {
    storage.setItem(STORAGE_KEY, JSON.stringify(state))
    return true
  } catch {
    return false
  }
}

function loadState(): AppState {
  let state = createInitialState()
  try {
    const stored = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null') as AppState | null
    if (stored?.version === VERSION && projects.every((project) => stored.rooms[project.id] || stored.deletedProjects.includes(project.id))) {
      state = stored
    }
  } catch {
    // Unreadable demo data: start again from the seed.
  }
  // A simulated run left unfinished by a reload is finished now: its timer is gone.
  state = proposalRules.finishAllRuns(state)
  state = agentRules.finishAllRuns(state)
  // Prototype-only: ?as=burak&lang=tr sets who is viewing (signed in) and in which language.
  const params = new URLSearchParams(window.location.search)
  const as = params.get('as')
  if (as && state.people[as] && state.people[as].role !== 'assistant') {
    state = { ...state, viewAs: as, signedIn: true }
  }
  const lang = params.get('lang')
  if (isLang(lang)) {
    const viewer = state.people[state.viewAs]
    state = {
      ...state,
      guestLanguage: lang,
      people: { ...state.people, [viewer.id]: { ...viewer, language: lang } },
    }
  }
  return state
}

function updateRoom(state: AppState, roomId: string, change: (room: Room) => Room, used = 0): AppState {
  return {
    ...state,
    seq: state.seq + used,
    rooms: { ...state.rooms, [roomId]: change(state.rooms[roomId]) },
  }
}

function updateViewer(state: AppState, change: Partial<Person>): AppState {
  const viewer = state.people[state.viewAs]
  return { ...state, people: { ...state.people, [viewer.id]: { ...viewer, ...change } } }
}

function assistantMessage(
  id: string,
  lang: Lang,
  text: string,
  translation?: string,
  options?: Bilingual[] | null,
): Message {
  return {
    ...(options ? { options: buildQuestionOptions(id, options) } : {}),
    id,
    authorId: 'assistant',
    at: new Date().toISOString(),
    lang,
    text,
    translation,
    scripted: true,
  }
}

// The sample's scripted lines that come with options, by the line's place in the script.
const lineOptions = (roomId: string, index: number): Bilingual[] | undefined => seeds[roomId]?.lineOptions?.[index]

function attempt(state: AppState, change: () => AppState): AppState {
  try {
    return change()
  } catch (failure) {
    if (failure instanceof ApiError) return state
    throw failure
  }
}

export function reducer(state: AppState, action: Action): AppState {
  const viewer = state.people[state.viewAs]

  switch (action.type) {
    case 'signIn': {
      // The simulated sign-in is always as the sample consultant.
      const consultant = state.people[startingViewer]
      const language = action.language ?? consultant.language
      return {
        ...state,
        signedIn: true,
        viewAs: consultant.id,
        guestLanguage: language,
        people: { ...state.people, [consultant.id]: { ...consultant, language } },
      }
    }

    case 'signOut':
      // The person's language carries over to the signed-out home.
      return { ...state, signedIn: false, guestLanguage: viewer.language }

    case 'guestLanguage':
      return { ...state, guestLanguage: action.lang }

    case 'viewAs':
      return { ...state, viewAs: action.id }

    case 'language':
      return updateViewer(state, { language: action.lang })

    case 'emailNotifications':
      return updateViewer(state, { emailNotifications: action.enabled })

    case 'send': {
      const message: Message = {
        id: `m${state.seq}`,
        authorId: viewer.id,
        at: new Date().toISOString(),
        lang: viewer.language,
        text: action.text,
        ...(action.answersOption ? { answersOption: action.answersOption } : {}),
      }
      return updateRoom(
        state,
        action.roomId,
        (room) => {
          // With no active conversation there is nowhere to write: nothing changes.
          if (!roomRules.activeOf(room)) return room
          const next = roomRules.addToActive(room, message)
          const line = scriptLine(room.scriptIndex)
          // With approval on, an owner's message produces a draft for Burak, not a reply. As in
          // the API, one draft waits at a time: while it does, another message makes no new one.
          const waiting = room.queue.some((item) => item.kind === 'message')
          // Review only: Off does nothing and Automatic answers after a short wait. An owner's
          // message calls the assistant, and so does @Lead from anyone.
          const mention = roomRules.mentionsLead(action.text)
          if (roomRules.activeOf(room)?.aiMode !== 'review' || (viewer.role !== 'owner' && !mention) || !line || waiting)
            return next
          const options = lineOptions(action.roomId, room.scriptIndex)
          const draft: QueueItem = {
            ...(options ? { options } : {}),
            id: `q${state.seq + 1}`,
            kind: 'message',
            ...(mention ? { mention: true } : {}),
            replyTo: viewer.id,
            lang: viewer.language,
            text: line[viewer.language],
            translation: line[otherLang(viewer.language)],
          }
          const consulted = agentRules.consultFor(state, action.roomId, next, draft as MessageDraft)
          return { ...consulted.room, queue: [...room.queue, consulted.draft], scriptIndex: room.scriptIndex + 1 }
        },
        2,
      )
    }

    case 'autoReply':
      return updateRoom(
        state,
        action.roomId,
        (room) => {
          const line = scriptLine(room.scriptIndex)
          const lang = state.people[action.replyTo].language
          const active = roomRules.activeOf(room)
          // The mode is read again now: Burak may have changed it during the wait.
          if (active?.aiMode !== 'automatic' || !line) return room
          const answers = [...active.messages].reverse().find((message) => message.authorId === action.replyTo)
          return {
            ...roomRules.addToActive(
              room,
              assistantMessage(
                `m${state.seq}`,
                lang,
                line[lang],
                line[otherLang(lang)],
                lineOptions(action.roomId, room.scriptIndex),
              ),
            ),
            posted: [
              ...room.posted,
              {
                id: `p${state.seq}`,
                conversationNumber: active.number,
                messageId: `m${state.seq}`,
                answersMessageId: answers?.id ?? null,
                mention: action.mention,
              },
            ],
            scriptIndex: room.scriptIndex + 1,
          }
        },
        1,
      )

    case 'draftFor':
      return updateRoom(
        state,
        action.roomId,
        (room) => {
          const line = scriptLine(room.scriptIndex)
          const writer = state.people[action.replyTo]
          if (!line || !roomRules.activeOf(room)) return room
          const options = lineOptions(action.roomId, room.scriptIndex)
          const draft: QueueItem = {
            ...(options ? { options } : {}),
            id: `q${state.seq}`,
            kind: 'message',
            ...(action.command ? { command: action.command } : {}),
            replyTo: writer.id,
            lang: writer.language,
            text: line[writer.language],
            translation: line[otherLang(writer.language)],
          }
          // The consult is Review mode only, as in the API.
          const consulted =
            roomRules.activeOf(room)?.aiMode === 'review'
              ? agentRules.consultFor(state, action.roomId, room, draft as MessageDraft)
              : { room, draft: draft as MessageDraft }
          return { ...consulted.room, queue: [...room.queue, consulted.draft], scriptIndex: room.scriptIndex + 1 }
        },
        1,
      )

    case 'react':
      return attempt(state, () =>
        summaryRules.react(state, action.roomId, action.statementId, action.version, action.kind, action.correction),
      )

    case 'approve':
      // A summary suggestion becomes a statement through demoProposals.ts (never Confirmed).
      if (state.rooms[action.roomId]?.queue.some((entry) => entry.id === action.itemId && entry.kind === 'statement')) {
        return attempt(state, () => proposalRules.approve(state, action.roomId, action.itemId).state)
      }
      return updateRoom(
        state,
        action.roomId,
        (room) => {
          const item = room.queue.find(
            (entry): entry is MessageDraft | JobFlowProposal => entry.id === action.itemId && entry.kind !== 'statement',
          )
          if (!item) return room
          // A change to a step that is no longer there stays in the queue; Burak can still reject it.
          if (item.kind === 'jobFlow' && !room.jobFlow.some((step) => step.id === item.stepId)) return room
          const queue = room.queue.filter((entry) => entry.id !== item.id)
          if (item.kind === 'message') {
            // The draft waits while no conversation is active: Burak can still reject it.
            if (!roomRules.activeOf(room)) return room
            return {
              ...roomRules.addToActive(
                room,
                assistantMessage(
                  `m${state.seq}`,
                  item.lang,
                  item.text,
                  item.translation,
                  action.options === undefined ? item.options : action.options,
                ),
              ),
              queue,
            }
          }
          // The known part replaces the step; what is still unknown follows it as a question.
          return {
            ...outputRules.withSteps(
              room,
              room.jobFlow.flatMap((step) => {
                if (step.id !== item.stepId) return [step]
                const known = { ...step, who: item.who, what: item.what, unknown: item.unknown ?? false }
                if (!item.stillUnknown) return [known]
                return [known, { ...step, ...item.stillUnknown, id: `${step.id}-unknown`, unknown: true }]
              }),
              new Date(action.now),
            ),
            queue,
          }
        },
        1,
      )

    case 'reject':
      return updateRoom(state, action.roomId, (room) => ({
        ...room,
        queue: room.queue.filter((entry) => entry.id !== action.itemId),
      }))

    case 'editItem':
      // Edited text exists only in the language Burak typed it in.
      return updateRoom(state, action.roomId, (room) => ({
        ...room,
        queue: room.queue.map((item): QueueItem => {
          if (item.id !== action.itemId) return item
          if (item.kind === 'message') return { ...item, text: action.text, translation: undefined }
          // A summary suggestion is edited as it is approved (approveProposal), not before.
          if (item.kind === 'statement') return item
          return {
            ...item,
            who: { [action.lang]: action.text },
            what: { [action.lang]: action.what ?? '' },
          }
        }),
      }))

    case 'proposalRun':
      return attempt(state, () => proposalRules.startRun(state, action.roomId, new Date(action.now)))

    case 'proposalWrite':
      return proposalRules.finishRun(state, action.roomId)

    case 'agentRun':
      return attempt(state, () =>
        agentRules.startRun(state, action.roomId, action.role, action.topic, new Date(action.now), action.focus),
      )

    case 'agentRunWrite':
      return agentRules.finishRun(state, action.roomId, action.runId)

    case 'agentToQueue':
      return attempt(state, () => agentRules.sendToQueue(state, action.roomId, action.runId))

    case 'editorRun':
      return attempt(state, () =>
        draftingRules.startDraftRun(state, action.roomId, action.output, action.conversation, new Date(action.now), action.focus),
      )

    case 'approveOutputDraft':
      return attempt(state, () =>
        draftingRules.approveOutputDraft(state, action.roomId, action.draftId, action.content, new Date(action.now)),
      )

    case 'rejectOutputDraft':
      return attempt(state, () => draftingRules.rejectOutputDraft(state, action.roomId, action.draftId))

    case 'approveProposal':
      return attempt(state, () => proposalRules.approve(state, action.roomId, action.itemId, action.edit).state)

    case 'stayHighLevel':
      return updateRoom(state, action.roomId, (room) => ({
        ...room,
        conversations: room.conversations.map((entry) =>
          entry.number === action.number ? { ...entry, stayHighLevel: action.on } : entry,
        ),
      }))

    case 'aiMode':
      // The same mode again changes nothing. Off closes the draft that waits; Review and
      // Automatic leave it, and drafts already waiting stay in the queue.
      return updateRoom(state, action.roomId, (room) => {
        const conversation = room.conversations.find((entry) => entry.number === action.number)
        if (!conversation || conversation.aiMode === action.mode) return room
        return {
          ...room,
          conversations: room.conversations.map((entry) =>
            entry === conversation ? { ...entry, aiMode: action.mode } : entry,
          ),
          queue: action.mode === 'off' ? room.queue.filter((item) => item.kind !== 'message') : room.queue,
        }
      })

    case 'stage':
      return attempt(state, () => roomRules.setStage(state, action.roomId, action.number, action.stage))

    case 'confirm':
      return attempt(state, () =>
        summaryRules.confirm(state, action.roomId, action.statementId, new Date(action.now)),
      )

    case 'editStatement':
      return attempt(state, () =>
        summaryRules.edit(state, action.roomId, action.statementId, action.input, new Date(action.now)),
      )

    case 'removeStatement':
      return attempt(state, () => {
        const removed = summaryRules.remove(state, action.roomId, action.statementId)
        // A suggestion that rewords the removed statement can no longer be approved: it goes too, so
        // the badges and the empty state count what is shown.
        const room = removed.rooms[action.roomId]
        return {
          ...removed,
          rooms: {
            ...removed.rooms,
            [action.roomId]: {
              ...room,
              queue: room.queue.filter((item) => !(item.kind === 'statement' && item.replaces === action.statementId)),
            },
          },
        }
      })

    case 'addStatement':
      return attempt(state, () => summaryRules.add(state, action.roomId, action.input))

    // The store has already run each of these once and let a refusal through to the
    // screen, so a refusal here cannot happen; the state stays as it was if it does.
    case 'createProject': {
      // Like the API: creating a project opens Conversation 1, with nothing in it yet.
      const created = peopleRules.createProject(state, action.id, action.draft)
      const startedAt = action.now ?? new Date().toISOString()
      return { ...created, rooms: { ...created.rooms, [action.id]: roomRules.newDemoRoom(startedAt) } }
    }

    case 'saveOutput':
      return attempt(state, () =>
        outputRules.saveOutput(state, action.projectId, action.kind, action.content as never, new Date(action.now)),
      )

    case 'finishConversation':
      return attempt(state, () => roomRules.finishActive(state, action.roomId, new Date(action.now)))

    case 'startConversation':
      return attempt(state, () => roomRules.startNext(state, action.roomId, new Date(action.now)).state)

    case 'saveProject':
      return peopleRules.saveProject(state, action.id, action.draft)

    case 'setImage':
      return imageRules.setImage(state, action.projectId, action.dataUrl)

    case 'removeImage':
      return imageRules.removeImage(state, action.projectId)

    case 'invite':
      return attempt(state, () => peopleRules.invite(state, action.projectId, action.input, new Date(action.now)).state)

    case 'revokeInvitation':
      return attempt(state, () => peopleRules.revokeInvitation(state, action.invitationId))

    case 'endSession':
      return attempt(state, () => peopleRules.endSession(state, action.sessionId, new Date(action.now)))

    case 'removeMember':
      return attempt(state, () =>
        peopleRules.removeMember(state, action.projectId, action.userId, new Date(action.now)),
      )

    case 'deletePerson':
      return attempt(state, () =>
        peopleRules.deletePerson(state, action.userId, action.confirmName, action.withMessages),
      )

    case 'deleteProject':
      return attempt(state, () => peopleRules.deleteProject(state, action.projectId, action.confirmName))

    case 'joinOn':
      return attempt(state, () => joinRules.turnOn(state, action.projectId))

    case 'joinOff':
      return attempt(state, () => joinRules.turnOff(state, action.projectId))

    case 'joinRenew':
      return attempt(state, () => joinRules.renew(state, action.projectId))

    case 'joinAsk':
      return attempt(
        state,
        () => joinRules.ask(state, action.code, action.input, action.device, new Date(action.now)).state,
      )

    case 'joinApprove':
      return attempt(
        state,
        () => joinRules.approve(state, action.requestId, action.displayName, new Date(action.now)).state,
      )

    case 'joinReject':
      return attempt(state, () => joinRules.reject(state, action.requestId, new Date(action.now)))

    case 'joinClaim':
      return attempt(state, () => joinRules.claim(state, new Date(action.now)))

    case 'reset':
      return createInitialState()
  }
}

// What the demo-only room screens use (queue, notes and the summary's actions).
interface DemoStore {
  state: AppState
  viewer: Person
  dispatch: (action: Action) => void
}

const DemoContext = createContext<DemoStore | null>(null)

function cardsFor(state: AppState, viewer: Person): ProjectCard[] {
  // Owners see the projects they are in, even if there is one; Burak sees all.
  return peopleRules
    .projectIds(state)
    .filter(
      (id) =>
        viewer.role === 'consultant' || (state.members[id] ?? []).some((member) => member.userId === viewer.id),
    )
    .map((id) => {
      const texts = peopleRules.textsOf(state, id)!
      return { id, title: texts.title, lead: texts.intro }
    })
}

// Burak's screens on the demo data. Nothing is sent; links are samples. Each action
// works out the next state with its pure function (which throws the refusal), keeps
// it in `latest` and then dispatches, and the reads use `latest`: a render's own
// state would still be the old one right after a change.
export function createConsultantActions(
  latest: { current: AppState },
  dispatch: (action: Action) => void,
  clipboard = browserClipboard,
  // Where the demo's own pages live, so a copied sample link opens the demo's ask-to-join page.
  linkBase = '',
  device = '',
  // Where the demo saves itself; a test passes one that is full.
  storage?: Pick<Storage, 'setItem'>,
) {
  const apply = (action: Action) => {
    latest.current = reducer(latest.current, action)
    dispatch(action)
  }
  const actions: Pick<
    Store,
    | 'createProject'
    | 'saveProject'
    | 'getProject'
    | 'uploadProjectImage'
    | 'removeProjectImage'
    | 'projectImageUrl'
    | 'invite'
    | 'listInvitations'
    | 'revokeInvitation'
    | 'copyInvitationLink'
    | 'copySignInLink'
    | 'listSessions'
    | 'endSession'
    | 'removeMember'
    | 'deletePerson'
    | 'deleteProject'
    | 'getOutput'
    | 'saveOutput'
    | 'privacyContact'
    | 'joinCanAsk'
    | 'joinAsk'
    | 'joinStatus'
    | 'joinContinue'
    | 'joinAsking'
    | 'turnOnJoinLink'
    | 'turnOffJoinLink'
    | 'renewJoinLink'
    | 'listJoinRequests'
    | 'approveJoinRequest'
    | 'rejectJoinRequest'
  > = {
    createProject: async (draft) => {
      const id = peopleRules.newProjectId(latest.current)
      apply({ type: 'createProject', id, draft, now: new Date().toISOString() })
      return id
    },
    saveProject: async (id, draft) => {
      if (!peopleRules.textsOf(latest.current, id)) throw new ApiError(404, null)
      apply({ type: 'saveProject', id, draft })
    },
    getProject: async (id) => peopleRules.detailsOf(latest.current, id),
    uploadProjectImage: async (projectId, file) => {
      if (!peopleRules.textsOf(latest.current, projectId)) throw new ApiError(404, null)
      // The size is checked before the file is read, as the API does.
      if (file.size > imageRules.DEMO_IMAGE_MAX_BYTES) throw new ApiError(413, null)
      const bytes = new Uint8Array(await file.arrayBuffer())
      const type = imageRules.checkImage(bytes)
      const action: Action = { type: 'setImage', projectId, dataUrl: imageRules.toDataUrl(bytes, type) }
      // An image that does not fit in the browser's storage is refused, and nothing changes.
      if (!saveState(reducer(latest.current, action), storage)) throw new ApiError(413, null)
      apply(action)
      return imageRules.imageVersionOf(latest.current, projectId)!
    },
    removeProjectImage: async (projectId) => {
      if (!peopleRules.textsOf(latest.current, projectId)) throw new ApiError(404, null)
      apply({ type: 'removeImage', projectId })
    },
    projectImageUrl: (projectId, version) => imageRules.imageUrlOf(latest.current, projectId, version),
    invite: async (projectId, input) => {
      const now = new Date()
      const { outcome } = peopleRules.invite(latest.current, projectId, input, now)
      apply({ type: 'invite', projectId, input, now: now.toISOString() })
      return outcome
    },
    listInvitations: async (projectId) => peopleRules.invitationsOf(latest.current, projectId),
    revokeInvitation: async (invitationId) => {
      peopleRules.revokeInvitation(latest.current, invitationId)
      apply({ type: 'revokeInvitation', invitationId })
    },
    copyInvitationLink: async (invitationId) => {
      peopleRules.checkInvitationOpen(latest.current, invitationId)
      return copyLink(async () => peopleRules.SAMPLE_LINK, clipboard())
    },
    copySignInLink: async (userId) => {
      peopleRules.sessionsOf(latest.current, userId)
      return copyLink(async () => peopleRules.SAMPLE_LINK, clipboard())
    },
    listSessions: async (userId) => peopleRules.sessionsOf(latest.current, userId),
    endSession: async (sessionId) => {
      const now = new Date()
      peopleRules.endSession(latest.current, sessionId, now)
      apply({ type: 'endSession', sessionId, now: now.toISOString() })
    },
    removeMember: async (projectId, userId) => {
      const now = new Date()
      peopleRules.removeMember(latest.current, projectId, userId, now)
      apply({ type: 'removeMember', projectId, userId, now: now.toISOString() })
    },

    deletePerson: async (userId, confirmName, withMessages) => {
      peopleRules.deletePerson(latest.current, userId, confirmName, withMessages)
      apply({ type: 'deletePerson', userId, confirmName, withMessages })
      return true
    },
    deleteProject: async (projectId, confirmName) => {
      peopleRules.deleteProject(latest.current, projectId, confirmName)
      apply({ type: 'deleteProject', projectId, confirmName })
      return true
    },

    getOutput: async (projectId, kind, conversation) =>
      outputRules.readOutput(latest.current, projectId, kind, conversation),
    saveOutput: async (projectId, kind, content) => {
      const now = new Date()
      // Refuses as the API does before anything is changed.
      outputRules.saveOutput(latest.current, projectId, kind, content, now)
      apply({ type: 'saveOutput', projectId, kind, content, now: now.toISOString() })
      const conversation = kind === 'nextGuide' ? (content as NextGuideContent).conversationNumber : undefined
      return outputRules.readOutput(latest.current, projectId, kind, conversation)!
    },

    privacyContact: async () => DEMO_PRIVACY_CONTACT,

    // Ask to join, both sides, on the demo data. The link is built when copied and
    // goes to the clipboard only; the state keeps the code, never the link.
    joinCanAsk: async (code) => joinRules.canAsk(latest.current, code),
    joinAsk: async (code, input) => {
      const now = new Date()
      const { status } = joinRules.ask(latest.current, code, input, device, now)
      apply({ type: 'joinAsk', code, input, device, now: now.toISOString() })
      return status
    },
    joinStatus: async (code) => joinRules.statusOf(latest.current, new Date(), code),
    joinContinue: async () => {
      const now = new Date()
      joinRules.claim(latest.current, now)
      apply({ type: 'joinClaim', now: now.toISOString() })
    },
    joinAsking: async (projectId) => {
      peopleRules.detailsOf(latest.current, projectId)
      return joinRules.isAsking(latest.current, projectId)
    },
    turnOnJoinLink: async (projectId) => {
      joinRules.turnOn(latest.current, projectId)
      apply({ type: 'joinOn', projectId })
      return copyLink(async () => joinRules.joinLink(latest.current, projectId, linkBase), clipboard())
    },
    turnOffJoinLink: async (projectId) => {
      joinRules.turnOff(latest.current, projectId)
      apply({ type: 'joinOff', projectId })
    },
    renewJoinLink: async (projectId) => {
      joinRules.renew(latest.current, projectId)
      apply({ type: 'joinRenew', projectId })
      return copyLink(async () => joinRules.joinLink(latest.current, projectId, linkBase), clipboard())
    },
    listJoinRequests: async (projectId) => joinRules.listRequests(latest.current, projectId, new Date()),
    approveJoinRequest: async (requestId, displayName) => {
      const now = new Date()
      const { displayName: name } = joinRules.approve(latest.current, requestId, displayName, now)
      apply({ type: 'joinApprove', requestId, displayName, now: now.toISOString() })
      return name
    },
    rejectJoinRequest: async (requestId) => {
      const now = new Date()
      joinRules.reject(latest.current, requestId, now)
      apply({ type: 'joinReject', requestId, now: now.toISOString() })
    },
  }
  return actions
}

// The discussion on the demo data, the same calls as the API's. A refusal is the same
// ApiError the API would give. Sending also runs the scripted assistant: a draft for Burak, or
// with automatic replies on, a reply after a short wait (`later` is injected for tests).
export function createRoomActions(
  latest: { current: AppState },
  dispatch: (action: Action) => void,
  later: (run: () => void, ms: number) => void = (run, ms) => void setTimeout(run, ms),
) {
  const apply = (action: Action) => {
    latest.current = reducer(latest.current, action)
    dispatch(action)
  }
  const actions: Pick<
    Store,
    | 'listConversations'
    | 'readMessages'
    | 'postMessage'
    | 'finishConversation'
    | 'startConversation'
    | 'setAiMode'
    | 'setStage'
    | 'setStayHighLevel'
  > = {
    listConversations: async (projectId) => roomRules.conversationsOf(latest.current, projectId),
    readMessages: async (projectId, number, cursor) =>
      roomRules.readMessages(latest.current, projectId, number, cursor),
    postMessage: async (projectId, number, text, answersOption) => {
      const clean = roomRules.checkToPost(latest.current, projectId, number, text, answersOption)
      const writer = latest.current.people[latest.current.viewAs]
      apply({ type: 'send', roomId: projectId, text: clean, answersOption })
      const mention = roomRules.mentionsLead(clean)
      const active = roomRules.activeOf(latest.current.rooms[projectId])
      if (active?.aiMode === 'automatic' && (writer.role === 'owner' || mention)) {
        later(
          () => apply({ type: 'autoReply', roomId: projectId, replyTo: writer.id, mention }),
          AUTO_REPLY_DELAY_MS,
        )
      }
      return roomRules.lastActiveMessage(latest.current, projectId)
    },
    setStayHighLevel: async (projectId, number, on) => {
      roomRules.checkToStayHighLevel(latest.current, projectId, number)
      apply({ type: 'stayHighLevel', roomId: projectId, number, on })
    },
    setAiMode: async (projectId, number, mode) => {
      roomRules.checkToSetMode(latest.current, projectId, number, mode)
      apply({ type: 'aiMode', roomId: projectId, number, mode })
    },
    setStage: async (projectId, number, stage) => {
      roomRules.setStage(latest.current, projectId, number, stage)
      apply({ type: 'stage', roomId: projectId, number, stage })
    },
    finishConversation: async (projectId) => {
      const now = new Date()
      roomRules.finishActive(latest.current, projectId, now)
      apply({ type: 'finishConversation', roomId: projectId, now: now.toISOString() })
    },
    startConversation: async (projectId) => {
      const now = new Date()
      const { conversation } = roomRules.startNext(latest.current, projectId, now)
      apply({ type: 'startConversation', roomId: projectId, now: now.toISOString() })
      return conversation
    },
  }
  return actions
}

// The shared summary on the demo data, the same calls as the API's: the rules refuse like the
// API does (demoSummary.ts), and every change answers with the statement as it now stands.
export function createSummaryActions(
  latest: { current: AppState },
  dispatch: (action: Action) => void,
  later: (run: () => void, ms: number) => void = (run, ms) => void setTimeout(run, ms),
) {
  const apply = (action: Action) => {
    latest.current = reducer(latest.current, action)
    dispatch(action)
  }
  const actions: Pick<
    Store,
    | 'loadSummary'
    | 'reactToStatement'
    | 'clearReaction'
    | 'addStatement'
    | 'confirmStatement'
    | 'editStatement'
    | 'removeStatement'
    | 'listProposals'
    | 'askForProposals'
    | 'approveProposal'
    | 'rejectProposal'
    | 'listAgentRuns'
    | 'askSpecialist'
    | 'sendRunToQueue'
    | 'askSummaryEditor'
    | 'listOutputDrafts'
    | 'approveOutputDraft'
    | 'rejectOutputDraft'
  > = {
    loadSummary: async (projectId) => summaryRules.readSummary(latest.current, projectId),
    reactToStatement: async (projectId, statementId, version, kind, correction) => {
      summaryRules.react(latest.current, projectId, statementId, version, kind, correction)
      apply({ type: 'react', roomId: projectId, statementId, version, kind, correction })
      return summaryRules.readStatement(latest.current, projectId, statementId)
    },
    clearReaction: async (projectId, statementId, version) => {
      summaryRules.react(latest.current, projectId, statementId, version, null)
      apply({ type: 'react', roomId: projectId, statementId, version, kind: null })
      return summaryRules.readStatement(latest.current, projectId, statementId)
    },
    addStatement: async (projectId, input) => {
      summaryRules.add(latest.current, projectId, input)
      const id = `s${latest.current.seq}`
      apply({ type: 'addStatement', roomId: projectId, input })
      return summaryRules.readStatement(latest.current, projectId, id)
    },
    confirmStatement: async (projectId, statementId) => {
      const now = new Date()
      summaryRules.confirm(latest.current, projectId, statementId, now)
      apply({ type: 'confirm', roomId: projectId, statementId, now: now.toISOString() })
      return summaryRules.readStatement(latest.current, projectId, statementId)
    },
    editStatement: async (projectId, statementId, input) => {
      const now = new Date()
      summaryRules.edit(latest.current, projectId, statementId, input, now)
      apply({ type: 'editStatement', roomId: projectId, statementId, input, now: now.toISOString() })
      return summaryRules.readStatement(latest.current, projectId, statementId)
    },
    removeStatement: async (projectId, statementId) => {
      summaryRules.remove(latest.current, projectId, statementId)
      apply({ type: 'removeStatement', roomId: projectId, statementId })
    },

    // The Lead's suggestions, simulated: the run is "written" a moment after it is asked for.
    listProposals: async (projectId) => proposalRules.readProposals(latest.current, projectId),
    askForProposals: async (projectId) => {
      const now = new Date()
      proposalRules.startRun(latest.current, projectId, now)
      apply({ type: 'proposalRun', roomId: projectId, now: now.toISOString() })
      later(() => apply({ type: 'proposalWrite', roomId: projectId }), proposalRules.DEMO_RUN_MS)
    },
    approveProposal: async (projectId, proposalId, edit) => {
      const { statementId } = proposalRules.approve(latest.current, projectId, proposalId, edit)
      apply({ type: 'approveProposal', roomId: projectId, itemId: proposalId, edit })
      return summaryRules.readStatement(latest.current, projectId, statementId)
    },
    rejectProposal: async (projectId, proposalId) => {
      proposalRules.checkToReject(latest.current, projectId, proposalId)
      apply({ type: 'reject', roomId: projectId, itemId: proposalId })
    },

    // The private specialists, simulated: the answer is "written" a moment after it is asked for.
    listAgentRuns: async (projectId) => agentRules.readRuns(latest.current, projectId),
    askSpecialist: async (projectId, role, topic, focus) => {
      const now = new Date()
      agentRules.startRun(latest.current, projectId, role, topic, now, focus)
      const runId = `ar${latest.current.seq}`
      apply({ type: 'agentRun', roomId: projectId, role, topic, focus, now: now.toISOString() })
      later(() => apply({ type: 'agentRunWrite', roomId: projectId, runId }), agentRules.DEMO_AGENT_RUN_MS)
    },
    // The Summary Editor, simulated like the specialists.
    listOutputDrafts: async (projectId) => draftingRules.readOutputDrafts(latest.current, projectId),
    askSummaryEditor: async (projectId, output, conversation, focus) => {
      const now = new Date()
      draftingRules.startDraftRun(latest.current, projectId, output, conversation, now, focus)
      const runId = `ar${latest.current.seq}`
      apply({ type: 'editorRun', roomId: projectId, output, conversation, focus, now: now.toISOString() })
      later(() => apply({ type: 'agentRunWrite', roomId: projectId, runId }), agentRules.DEMO_AGENT_RUN_MS)
    },
    approveOutputDraft: async (projectId, draftId, content) => {
      const now = new Date()
      draftingRules.approveOutputDraft(latest.current, projectId, draftId, content, now)
      apply({ type: 'approveOutputDraft', roomId: projectId, draftId, content, now: now.toISOString() })
    },
    rejectOutputDraft: async (projectId, draftId) => {
      draftingRules.rejectOutputDraft(latest.current, projectId, draftId)
      apply({ type: 'rejectOutputDraft', roomId: projectId, draftId })
    },
    sendRunToQueue: async (projectId, runId) => {
      agentRules.checkToQueue(latest.current, projectId, runId)
      apply({ type: 'agentToQueue', roomId: projectId, runId })
    },
  }
  return actions
}

// The assistant's drafts on the demo data, the same calls as the API's. They are the scripted
// message drafts in the demo queue; Burak's only, and refused like the API refuses.
export function createDraftActions(latest: { current: AppState }, dispatch: (action: Action) => void) {
  const apply = (action: Action) => {
    latest.current = reducer(latest.current, action)
    dispatch(action)
  }
  const actions: Pick<Store, 'listDrafts' | 'askLead' | 'approveDraft' | 'rejectDraft' | 'redraftDraft'> = {
    listDrafts: async (projectId) => roomRules.draftsOf(latest.current, projectId),
    askLead: async (projectId, number, command) => {
      roomRules.checkToAsk(latest.current, projectId, number)
      apply({ type: 'draftFor', roomId: projectId, replyTo: latest.current.viewAs, command })
    },
    approveDraft: async (projectId, draftId, text, options) => {
      const draft = roomRules.openDraft(latest.current, projectId, draftId, 'draft_not_ready')
      const edited = roomRules.checkToApprove(latest.current, projectId, draft, text)
      const checked = roomRules.checkOptions(options)
      if (edited !== undefined) {
        const lang = latest.current.people[latest.current.viewAs].language
        apply({ type: 'editItem', roomId: projectId, itemId: draftId, lang, text: edited })
      }
      apply({ type: 'approve', roomId: projectId, itemId: draftId, now: new Date().toISOString(), options: checked })
    },
    rejectDraft: async (projectId, draftId) => {
      roomRules.openDraft(latest.current, projectId, draftId, 'draft_not_open')
      apply({ type: 'reject', roomId: projectId, itemId: draftId })
    },
    redraftDraft: async (projectId, draftId) => {
      const draft = roomRules.openDraft(latest.current, projectId, draftId, 'draft_not_redraftable')
      roomRules.checkToRedraft(latest.current, projectId)
      apply({ type: 'reject', roomId: projectId, itemId: draftId })
      apply({ type: 'draftFor', roomId: projectId, replyTo: draft.replyTo, command: draft.command })
    },
  }
  return actions
}

export function DemoProvider({ children }: { children: ReactNode }) {
  const codeRequest = useRef({ until: 0, tries: 0 })
  const [state, dispatch] = useReducer(reducer, undefined, loadState)
  // The one message the demo can leave on the list: a room that could not be opened.
  const [notice, setNotice] = useState<NoticeKey | null>(null)
  const viewer = state.people[state.viewAs]
  // The newest state, kept in step with every change the people actions make, so
  // a read right after a change sees it without waiting for a new render.
  const latest = useRef(state)
  latest.current = state

  useEffect(() => {
    saveState(state)
  }, [state])

  const me: Me | null = state.signedIn
    ? {
        id: viewer.id,
        displayName: viewer.name,
        uiLanguage: viewer.language,
        isConsultant: viewer.role === 'consultant',
        emailNotifications: viewer.emailNotifications !== false,
      }
    : null

  const store: Store = {
    status: state.signedIn ? 'signedIn' : 'signedOut',
    me,
    language: state.signedIn ? viewer.language : state.guestLanguage,
    setLanguage: (lang) => dispatch(state.signedIn ? { type: 'language', lang } : { type: 'guestLanguage', lang }),
    setEmailNotifications: (enabled) => dispatch({ type: 'emailNotifications', enabled }),
    projects: state.signedIn ? cardsFor(state, viewer) : null,
    projectsError: null,
    notice,
    actionError: null,
    // No email is sent in the demo; the screen says so.
    requestLink: async () => {
      codeRequest.current = { until: Date.now() + 600_000, tries: 5 }
    },
    redeem: async (credential, chosenLanguage) => {
      if (credential && typeof credential !== 'string') {
        const request = codeRequest.current
        if (request.until <= Date.now() || request.tries-- <= 0 || credential.code !== sampleSignInCode) {
          throw new ApiError(400, 'link_not_valid')
        }
      }
      codeRequest.current.until = 0
      setNotice(null)
      dispatch({ type: 'signIn', language: chosenLanguage ?? undefined })
    },
    signOut: async () => {
      setNotice(null)
      forgetUnsent(viewer.id)
      dispatch({ type: 'signOut' })
    },
    demoSignIn: () => {
      setNotice(null)
      dispatch({ type: 'signIn', language: state.guestLanguage })
    },
    // A refusal leaves the same "project gone" notice on the list as the api build does.
    // The idea page's content; the demo's own state, read the same way as the room.
    loadIdea: async (projectId) => roomRules.ideaOf(latest.current, projectId),
    loadRoom: async (projectId) => {
      try {
        const room = roomRules.roomOf(latest.current, projectId)
        setNotice(null)
        return room
      } catch (failure) {
        if (failure instanceof ApiError && failure.status === 404) setNotice('projectGone')
        throw failure
      }
    },

    ...createRoomActions(latest, dispatch),
    ...createDraftActions(latest, dispatch),
    ...createSummaryActions(latest, dispatch),
    ...createConsultantActions(
      latest,
      dispatch,
      browserClipboard,
      window.location.origin + import.meta.env.BASE_URL.replace(/\/$/, ''),
      window.navigator.userAgent,
    ),
  }

  return (
    <StoreContext.Provider value={store}>
      <DemoContext.Provider value={{ state, viewer, dispatch }}>{children}</DemoContext.Provider>
    </StoreContext.Provider>
  )
}

export function useDemoStore(): DemoStore {
  const store = useContext(DemoContext)
  if (!store) throw new Error('useDemoStore must be used inside the demo StoreProvider')
  return store
}
