// Small rules of the room, as plain code so they can be tested.
import { ApiError, statusEffect } from '../api/client'
import type { Text } from '../projects/types'
import type { ConversationSummary, Room, RoomMember } from './context'
import { answerText } from './questionRules'

// Where a project's room lives. The one place that builds these addresses.
export function roomPath(projectId: string, section = ''): string {
  return `/projects/${encodeURIComponent(projectId)}${section ? `/${section}` : ''}`
}

// Whether the room on screen stays after loading it again failed: yes for the same project,
// unless the server says the person is signed out or the project is gone.
export function keepsRoom(heldId: string | undefined, projectId: string, failure: unknown): boolean {
  if (heldId !== projectId) return false
  return !(failure instanceof ApiError && statusEffect(failure.status) !== null)
}

// The idea page's "still unclear": the shared summary's open statements, as they stand now. The
// summary a screen reads holds no removed statement, so none is ever listed.
export function openQuestionsOf(statements: Array<{ group: string; text: Text }>): Text[] {
  return statements.filter((statement) => statement.group === 'open').map((statement) => statement.text)
}

// Whether the idea page's hero shows the project's image instead of the illustration: the
// project has one, and that version has not failed to load.
export function showsHeroImage(imageVersion: string | null, failedVersion: string | null): imageVersion is string {
  return imageVersion !== null && imageVersion !== failedVersion
}

// `@Lead` as a word, in any case, in anyone's message. Other @names call nothing.
export const mentionsLead = (text: string): boolean => /(^|[^\p{L}\p{N}_])@lead(?![\p{L}\p{N}_])/iu.test(text)

// What is sent when "Ask the AI assistant" is pressed: the same message with @Lead in front,
// so it takes the ordinary @Lead path. Nothing typed stays nothing.
export const withLeadAsk = (text: string, ask: boolean): string =>
  ask && text && !mentionsLead(text) ? `@Lead ${text}` : text

// The API's limit on a message's length, also used for a draft Burak edits.
export const MAX_MESSAGE_LENGTH = 4000

// What Send posts: with an answer chosen, its label and the typed note; otherwise the typed
// message, with @Lead in front while asking. The limit is on the whole of it.
export function outgoingMessage(typed: string, answerLabel: string | null, askLead: boolean): { text: string; tooLong: boolean } {
  const text = answerLabel !== null ? answerText(answerLabel, typed) : withLeadAsk(typed.trim(), askLead)
  return { text, tooLong: text.length > MAX_MESSAGE_LENGTH }
}

// What stays in the box when the conversation is found finished: a chosen answer goes in with
// its note, so the choice is not lost. Anything else stays as typed.
export const keptOnFinish = (typed: string, answerLabel: string | null): string =>
  answerLabel !== null ? answerText(answerLabel, typed) : typed

// The conversation the room's header names: the active one, else the latest.
export function shownConversation(conversations: ConversationSummary[]): ConversationSummary | undefined {
  const latest = [...conversations].sort((a, b) => b.number - a.number)
  return latest.find((conversation) => conversation.state === 'active') ?? latest[0]
}

// Whether the room's Discussion nav item and Join discussion button show: the room has a
// conversation (finished ones stay readable). The same in both builds.
export function hasDiscussion(room: Room): boolean {
  return room.conversations.length > 0
}

// The conversation the Discussion shows: the one named in the address (?c=<number>) if the
// room has it, else the one the header names (the active one, or the latest).
export function conversationToShow(conversations: ConversationSummary[], requested: string | null): number | undefined {
  const asked = requested !== null && /^\d+$/.test(requested) ? Number(requested) : undefined
  if (asked !== undefined && conversations.some((conversation) => conversation.number === asked)) return asked
  return shownConversation(conversations)?.number
}

// The people shown beside the discussion: Burak first, then the owners as the API listed them.
// There is no limit on owners, and the AI assistant is not a member, so it is not here.
export function participantRows(room: Room): { userId: string; name: string; role: RoomMember['role'] }[] {
  const rows = room.members.map(({ userId, displayName, role }) => ({ userId, name: displayName, role }))
  return [...rows.filter((row) => row.role === 'consultant'), ...rows.filter((row) => row.role !== 'consultant')]
}

// The number on the participants button: the people and the AI assistant, which is listed after them.
export function participantCount(room: Room): number {
  return participantRows(room).length + 1
}

// What this person may do in the conversation shown. Anyone in the project writes in the
// active conversation and nowhere else; only Burak finishes it, and starts the next one
// when none is active. The server decides again on every call.
export function conversationControls(
  viewer: { isConsultant: boolean },
  room: Room,
  shownNumber: number,
): { canWrite: boolean; canFinish: boolean; canStart: boolean } {
  const canWrite = room.conversations.some(
    (conversation) => conversation.number === shownNumber && conversation.state === 'active',
  )
  const noneActive = !room.conversations.some((conversation) => conversation.state === 'active')
  return { canWrite, canFinish: viewer.isConsultant && canWrite, canStart: viewer.isConsultant && noneActive }
}

// Whether the "a reply may appear later" line shows under the thread: only to an owner, in a
// conversation they can write in, while their own message is the last one.
export function showsAfterSend(
  viewer: { id: string; isConsultant: boolean } | null,
  canWrite: boolean,
  last: { authorId: string } | undefined,
): boolean {
  return canWrite && viewer !== null && !viewer.isConsultant && last?.authorId === viewer.id
}
