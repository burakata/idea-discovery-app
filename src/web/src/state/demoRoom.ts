// The demo's side of the room: pure functions on the demo state, like demoPeople.ts, so
// its rules can be tested without React. Only the demo build includes this file.
import { ApiError } from '../api/client'
import { emptyContent } from '../api/room'
import { DEFAULT_LANG } from '../languages'
import type { Bilingual } from '../projects/types'
import { scriptLine } from '../demo/script'
import type {
  AiMode,
  ConversationStage,
  ConversationSummary,
  Draft,
  IdeaPageContent,
  MessagePage,
  QuestionAnswer,
  QuestionOption,
  Room,
  RoomMessage,
  SourceMessage,
} from './context'
import { isAiMode } from './aiMode'
import * as peopleRules from './demoPeople'
import { businessesOf, emptyOutputs, latestOf, snapshotOf, topicOf } from './outputRules'
import { cleanOptions, givenOptions } from './questionRules'
import { MAX_MESSAGE_LENGTH, openQuestionsOf } from './roomRules'
import type { AppState, DemoConversation, DemoOutputs, Message, MessageDraft, PostedReply, Room as DemoRoom } from './types'

// A sample room's Conversation 1 starts on a fixed day, so the seed stays the same.
export const SAMPLE_STARTED_AT = '2026-11-12T09:00:00.000Z'

// What the API does when Burak creates a project: Conversation 1, active, and nothing else.
export function newDemoRoom(startedAt: string): DemoRoom {
  return {
    conversations: [{ number: 1, state: 'active', startedAt, finishedAt: null, aiMode: 'review', messages: [] }],
    statements: [],
    jobFlow: [],
    outputs: emptyOutputs(),
    queue: [],
    suggestions: [],
    proposalRun: null,
    posted: [],
    agentRuns: [],
    outputDrafts: [],
    scriptIndex: 0,
  }
}

export const activeOf = (room: DemoRoom): DemoConversation | undefined =>
  room.conversations.find((conversation) => conversation.state === 'active')

// Messages go to the active conversation only. With none, the room is returned as it was.
export function addToActive(room: DemoRoom, message: Message): DemoRoom {
  const active = activeOf(room)
  if (!active) return room
  return {
    ...room,
    conversations: room.conversations.map((conversation) =>
      conversation === active ? { ...conversation, messages: [...conversation.messages, message] } : conversation,
    ),
  }
}

// What the API sends: Burak gets the mode, an owner only whether the assistant is paused.
const summaryOf =
  (consultant: boolean, outputs: DemoOutputs) =>
  ({ number, state, startedAt, finishedAt, aiMode, stayHighLevel, stage }: DemoConversation): ConversationSummary => {
    const topic = topicOf(outputs.nextGuide, number)
    return {
      number,
      state,
      startedAt,
      finishedAt,
      ...(consultant ? { aiMode, stayHighLevel: stayHighLevel === true } : {}),
      ...(aiMode === 'off' ? { aiPaused: true as const } : {}),
      ...(stage && stage !== 'understanding' ? { stage } : {}),
      ...(topic ? { topic } : {}),
    }
  }

const isConsultant = (state: AppState) => state.people[state.viewAs].role === 'consultant'

// `@Lead` as a word, in any case, in anyone's message. Other @names call nothing.
export const mentionsLead = (text: string): boolean => /(^|[^\p{L}\p{N}_])@lead(?![\p{L}\p{N}_])/iu.test(text)

// Throws a 404 when the project does not exist, or when the viewer is an owner who is not
// in it: the same answer for both, so a room's existence is not revealed.
export function roomOf(state: AppState, projectId: string): Room {
  const details = peopleRules.detailsOf(state, projectId)
  const viewer = state.people[state.viewAs]
  if (viewer.role === 'owner' && !details.members.some((member) => member.userId === viewer.id)) {
    throw new ApiError(404, null)
  }

  // Burak's own project starts with no content; a sample project's starts from its seed. The idea
  // page shows the latest saved version of each output, and the shared summary's open statements.
  const own = state.rooms[projectId]
  const content = emptyContent()
  if (own) {
    content.jobFlow = own.jobFlow
    content.statements = own.statements
    content.openQuestions = openQuestionsOf(own.statements)
    const cards = latestOf(own.outputs, 'similarBusinesses')
    content.similarBusinesses = cards ? businessesOf(cards.content) : []
    const snapshot = snapshotOf(latestOf(own.outputs, 'ideaSnapshot')?.content)
    content.understanding = snapshot ? [snapshot] : []
  }

  return {
    id: projectId,
    title: details.title,
    intro: details.intro,
    imageVersion: details.imageVersion,
    members: details.members.map(({ userId, displayName, role }) => ({ userId, displayName, role })),
    conversations: own ? own.conversations.map(summaryOf(isConsultant(state), own.outputs)) : [],
    content,
  }
}

// What the idea page shows, from the same room the demo's other screens read.
export function ideaOf(state: AppState, projectId: string): IdeaPageContent {
  const { jobFlow, understanding, openQuestions, similarBusinesses, statements } = roomOf(state, projectId).content
  return { jobFlow, understanding, openQuestions, similarBusinesses, hasStatements: statements.length > 0 }
}

function roomOrRefuse(state: AppState, projectId: string): DemoRoom {
  roomOf(state, projectId)
  const own = state.rooms[projectId]
  if (!own) throw new ApiError(404, null)
  return own
}

export function conversationsOf(state: AppState, projectId: string): ConversationSummary[] {
  const room = roomOrRefuse(state, projectId)
  return room.conversations.map(summaryOf(isConsultant(state), room.outputs))
}

// A message as the API would give it. Someone who is no longer in the project is marked as
// having left and shown with no role; the assistant is not a member, so it never "leaves".
function toRoomMessage(state: AppState, projectId: string, message: Message): RoomMessage {
  const person = state.people[message.authorId]
  const left =
    person.role !== 'assistant' &&
    !(state.members[projectId] ?? []).some((member) => member.userId === message.authorId)
  const authorRole = left ? null : person.role === 'consultant' ? 'consultant' : person.role === 'owner' ? 'owner' : 'assistant'
  return {
    id: message.id,
    authorId: message.authorId,
    authorName: person.name,
    authorRole,
    authorLeft: left,
    text: message.text,
    language: message.lang,
    translation: message.translation ?? null,
    createdAt: message.at,
    ...(message.scripted ? { tag: 'scripted' as const } : {}),
    ...(message.answersOption ? { answersOption: message.answersOption } : {}),
    ...(message.options ? { question: { options: message.options, answers: answersTo(state, projectId, message.options) } } : {}),
  }
}

// Each person's newest answer to one question, oldest first, as the API gives them.
function answersTo(state: AppState, projectId: string, options: QuestionOption[]): QuestionAnswer[] {
  const ids = new Set(options.map((option) => option.id))
  const latest = new Map<string, QuestionAnswer>()
  for (const message of (state.rooms[projectId]?.conversations ?? []).flatMap((entry) => entry.messages)) {
    if (!message.answersOption || !ids.has(message.answersOption)) continue
    // Deleted first, so the person moves to the end: the order is that of the newest answers.
    latest.delete(message.authorId)
    latest.set(message.authorId, {
      authorId: message.authorId,
      authorName: state.people[message.authorId].name,
      optionId: message.answersOption,
      messageId: message.id,
    })
  }
  return [...latest.values()]
}

// The messages a statement or a suggestion rests on, as the API's sources give them: as written,
// with the other language's version as the translation. The assistant's lines are never a source.
export function sourceMessages(state: AppState, projectId: string, ids: string[]): SourceMessage[] {
  const room = state.rooms[projectId]
  if (!room) return []
  return ids.flatMap((id) => {
    for (const conversation of room.conversations) {
      const at = conversation.messages.findIndex((message) => message.id === id)
      if (at === -1) continue
      const message = toRoomMessage(state, projectId, conversation.messages[at])
      if (message.authorRole === 'assistant') return []
      return [
        {
          messageId: message.id,
          conversationNumber: conversation.number,
          number: at + 1,
          authorName: message.authorName,
          authorRole: message.authorRole ?? 'former participant',
          authorLeft: message.authorLeft,
          text: message.text,
          language: message.language,
          createdAt: message.createdAt,
          translation: message.translation,
        },
      ]
    }
    return []
  })
}

// The questions already read whose answers have changed since.
function answeredSince(messages: Message[], after: number): Message[] {
  const answered = new Set(messages.slice(after).flatMap((message) => message.answersOption ?? []))
  return messages.slice(0, after).filter((message) => message.options?.some((option) => answered.has(option.id)))
}

// The cursor is the number of messages read, like the API's opaque one.
export function readMessages(state: AppState, projectId: string, number: number, cursor?: string): MessagePage {
  const conversation = roomOrRefuse(state, projectId).conversations.find((entry) => entry.number === number)
  if (!conversation) throw new ApiError(404, null)
  let after = 0
  if (cursor !== undefined) {
    const match = /^(\d+)-(\d+)$/.exec(cursor)
    if (!match || Number(match[1]) !== number) throw new ApiError(400, 'invalid_cursor')
    after = Number(match[2])
  }
  return {
    messages: conversation.messages.slice(after).map((message) => toRoomMessage(state, projectId, message)),
    updated: answeredSince(conversation.messages, after).map((message) => toRoomMessage(state, projectId, message)),
    cursor: `${number}-${conversation.messages.length}`,
  }
}

// Refuses like the API does: an unknown conversation is 404, a bad text is 400 or 413, and a
// conversation that is not (or no longer) the active one is 409. Returns the text to store.
export function checkToPost(
  state: AppState,
  projectId: string,
  number: number,
  text: string,
  answersOption?: string,
): string {
  const room = roomOrRefuse(state, projectId)
  if (!room.conversations.some((entry) => entry.number === number)) throw new ApiError(404, null)
  const clean = text.trim()
  if (!clean) throw new ApiError(400, 'message_not_valid')
  if (clean.length > MAX_MESSAGE_LENGTH) throw new ApiError(413, null)
  // Only an option of a question in this same conversation can be answered.
  const messages = room.conversations.find((entry) => entry.number === number)?.messages ?? []
  if (answersOption !== undefined && !messages.some((m) => m.options?.some((option) => option.id === answersOption)))
    throw new ApiError(400, 'message_not_valid')
  if (activeOf(room)?.number !== number) throw new ApiError(409, 'no_active_conversation')
  return clean
}

// The newest message of the active conversation, as the API would return it after a post.
export function lastActiveMessage(state: AppState, projectId: string): RoomMessage {
  const messages = activeOf(roomOrRefuse(state, projectId))?.messages ?? []
  return toRoomMessage(state, projectId, messages[messages.length - 1])
}

export function consultantRoom(state: AppState, projectId: string): DemoRoom {
  const room = roomOrRefuse(state, projectId)
  if (state.people[state.viewAs].role !== 'consultant') throw new ApiError(403, null)
  return room
}

// Only Burak finishes the active conversation. It stays readable and nobody can write in it.
export function finishActive(state: AppState, projectId: string, now: Date): AppState {
  const room = consultantRoom(state, projectId)
  const active = activeOf(room)
  if (!active) throw new ApiError(409, 'no_active_conversation')
  const finished = { ...active, state: 'finished' as const, finishedAt: now.toISOString() }
  return {
    ...state,
    rooms: {
      ...state.rooms,
      [projectId]: {
        ...room,
        conversations: room.conversations.map((conversation) => (conversation === active ? finished : conversation)),
      },
    },
  }
}

// Only Burak starts the next one, and only when none is active. Its number is the highest + 1.
export function startNext(
  state: AppState,
  projectId: string,
  now: Date,
): { state: AppState; conversation: ConversationSummary } {
  const room = consultantRoom(state, projectId)
  if (activeOf(room)) throw new ApiError(409, 'conversation_active')
  const number = Math.max(0, ...room.conversations.map((conversation) => conversation.number)) + 1
  const started: DemoConversation = {
    number,
    state: 'active',
    startedAt: now.toISOString(),
    finishedAt: null,
    aiMode: 'review',
    messages: [],
  }
  return {
    state: {
      ...state,
      rooms: { ...state.rooms, [projectId]: { ...room, conversations: [...room.conversations, started] } },
    },
    conversation: summaryOf(true, room.outputs)(started),
  }
}

// The demo's drafts are the message drafts in its queue, all scripted and all ready. The API's
// codes for a refused call are used, plus one of its own when the scripted lines have run out.
export const messageDrafts = (room: DemoRoom): MessageDraft[] =>
  room.queue.filter((item): item is MessageDraft => item.kind === 'message')

function toDraft(state: AppState, item: MessageDraft, active: DemoConversation): Draft {
  const writer = state.people[item.replyTo]
  const answered =
    writer.role === 'owner' || item.mention
      ? [...active.messages].reverse().find((message) => message.authorId === writer.id)
      : undefined
  return {
    id: item.id,
    conversationNumber: active.number,
    state: 'ready',
    text: item.text,
    language: item.lang,
    trigger: item.fromSpecialist ? 'specialist' : item.mention ? 'mention' : writer.role === 'consultant' ? 'consultant' : 'owner_message',
    command: item.command ?? null,
    answersMessageId: answered?.id ?? null,
    stale: false,
    failureReason: null,
    translation: item.translation ?? null,
    ...(item.consult ? { consult: item.consult } : {}),
    createdAt: answered?.at ?? active.startedAt,
    ...(item.options ? { options: item.options } : {}),
  }
}

// A reply the assistant posted by itself, shown as a draft that needs nothing.
function toPostedDraft(active: DemoConversation, reply: PostedReply): Draft {
  const message = active.messages.find((entry) => entry.id === reply.messageId)
  return {
    id: reply.id,
    conversationNumber: active.number,
    state: 'published',
    text: message?.text ?? '',
    language: message?.lang ?? DEFAULT_LANG,
    trigger: reply.mention ? 'mention' : 'owner_message',
    answersMessageId: reply.answersMessageId,
    stale: false,
    failureReason: null,
    translation: message?.translation ?? null,
    createdAt: message?.at ?? active.startedAt,
    ...(message?.options
      ? { options: givenOptions({ options: message.options, answers: [] }) }
      : {}),
  }
}

// Burak's only, newest first, from the active conversation. A reply posted automatically is
// newer than the draft it did not touch, so it comes first.
export function draftsOf(state: AppState, projectId: string): Draft[] {
  const room = consultantRoom(state, projectId)
  const active = activeOf(room)
  if (!active) return []
  const posted = room.posted.filter((reply) => reply.conversationNumber === active.number)
  return [
    ...posted.map((reply) => toPostedDraft(active, reply)).reverse(),
    ...messageDrafts(room)
      .map((item) => toDraft(state, item, active))
      .reverse(),
  ]
}

// Only Burak sets the stage, and only of the active conversation.
export function setStage(state: AppState, projectId: string, number: number, stage: ConversationStage): AppState {
  const room = consultantRoom(state, projectId)
  if (!room.conversations.some((entry) => entry.number === number)) throw new ApiError(404, null)
  if (activeOf(room)?.number !== number) throw new ApiError(409, 'conversation_not_active')
  const conversations = room.conversations.map((entry) => (entry.number === number ? { ...entry, stage } : entry))
  return { ...state, rooms: { ...state.rooms, [projectId]: { ...room, conversations } } }
}

// Only Burak sets the mode, only in the active conversation, only to a mode that exists.
export function checkToSetMode(state: AppState, projectId: string, number: number, mode: AiMode): void {
  const room = consultantRoom(state, projectId)
  if (!room.conversations.some((entry) => entry.number === number)) throw new ApiError(404, null)
  if (!isAiMode(mode)) throw new ApiError(400, 'invalid_mode')
  if (activeOf(room)?.number !== number) throw new ApiError(409, 'conversation_not_active')
}

// Burak sets "stay high-level" only in the active conversation, as the API does (409 otherwise).
export function checkToStayHighLevel(state: AppState, projectId: string, number: number): void {
  const room = consultantRoom(state, projectId)
  if (!room.conversations.some((entry) => entry.number === number)) throw new ApiError(404, null)
  if (activeOf(room)?.number !== number) throw new ApiError(409, 'conversation_not_active')
}

// In Off the assistant does nothing: asking, approving and regenerating are refused.
function refuseWhenOff(room: DemoRoom): void {
  if (activeOf(room)?.aiMode === 'off') throw new ApiError(409, 'ai_off')
}

// Whether asking for a draft in this conversation works now; throws the API's refusal when not.
export function checkToAsk(state: AppState, projectId: string, number: number): void {
  const room = consultantRoom(state, projectId)
  if (!room.conversations.some((entry) => entry.number === number)) throw new ApiError(404, null)
  if (activeOf(room)?.number !== number) throw new ApiError(409, 'conversation_not_active')
  refuseWhenOff(room)
  if (messageDrafts(room).length > 0) throw new ApiError(409, 'draft_open')
  if (!scriptLine(room.scriptIndex)) throw new ApiError(409, 'demo_script_done')
}

// The draft Burak decides on. `missing` is the code for a draft that is no longer there.
export function openDraft(
  state: AppState,
  projectId: string,
  draftId: string,
  missing: 'draft_not_ready' | 'draft_not_open' | 'draft_not_redraftable',
): MessageDraft {
  const room = consultantRoom(state, projectId)
  const found = messageDrafts(room).find((item) => item.id === draftId)
  if (!found) throw new ApiError(409, missing)
  return found
}

// Approving posts into the active conversation only, and an edit is checked like a message.
export function checkToApprove(state: AppState, projectId: string, draft: MessageDraft, text?: string): string | undefined {
  const room = consultantRoom(state, projectId)
  if (!activeOf(room)) throw new ApiError(409, 'conversation_not_active')
  refuseWhenOff(room)
  if (text === undefined) return undefined
  const clean = text.trim()
  if (!clean || clean.length > MAX_MESSAGE_LENGTH) throw new ApiError(400, 'invalid_request')
  return clean === draft.text ? undefined : clean
}

// Burak's options on approving, checked like the API checks them: left out keeps the draft's
// (undefined), null or an empty list makes a plain question (null).
export function checkOptions(options?: Bilingual[] | null): Bilingual[] | null | undefined {
  if (options === undefined) return undefined
  if (options === null || options.length === 0) return null
  const clean = cleanOptions(options)
  if (!clean) throw new ApiError(400, 'invalid_request')
  return clean
}

// A new scripted draft in place of an old one needs a line left in the script.
export function checkToRedraft(state: AppState, projectId: string): void {
  const room = consultantRoom(state, projectId)
  if (!activeOf(room)) throw new ApiError(409, 'conversation_not_active')
  refuseWhenOff(room)
  if (!scriptLine(room.scriptIndex)) throw new ApiError(409, 'demo_script_done')
}
