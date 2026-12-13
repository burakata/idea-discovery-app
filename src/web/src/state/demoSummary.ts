// The demo's side of the shared summary: pure functions on the demo state, like demoRoom.ts, that
// refuse as SummaryEndpoints.cs does (same status and code) so the screens cannot tell the two
// apart. Only the demo build includes this file.
import { ApiError } from '../api/client'
import { MAX_SUMMARY_TEXT } from '../api/summary'
import { LANGS, type Lang } from '../languages'
import type { Bilingual, Text } from '../projects/types'
import type { SummaryInput, SummaryKind, SummaryPerson, SummaryStatement } from './context'
import { activeOf, roomOf, sourceMessages } from './demoRoom'
import type { AppState, Reaction, Room, Statement } from './types'

// A text typed in one language only (a queue proposal, an edit) shows in the other one too, as
// the demo's text does everywhere. The API never has a gap: Burak writes every language.
export function fullText(text: Text): Bilingual {
  const any = LANGS.map((lang) => text[lang]).find((value) => value) ?? ''
  return Object.fromEntries(LANGS.map((lang) => [lang, text[lang] || any])) as Bilingual
}

const viewerOf = (state: AppState) => state.people[state.viewAs]

// The room of a project the viewer may see; 404 as for any non-member.
function roomFor(state: AppState, projectId: string): Room {
  roomOf(state, projectId)
  const room = state.rooms[projectId]
  if (!room) throw new ApiError(404, null)
  return room
}

function consultantRoom(state: AppState, projectId: string): Room {
  const room = roomFor(state, projectId)
  if (viewerOf(state).role !== 'consultant') throw new ApiError(403, null)
  return room
}

function ownerRoom(state: AppState, projectId: string): Room {
  const room = roomFor(state, projectId)
  if (viewerOf(state).role === 'consultant') throw new ApiError(403, 'consultant_cannot_react')
  return room
}

function personOf(state: AppState, projectId: string, id: string): SummaryPerson {
  const person = state.people[id]
  return {
    id,
    name: person?.name ?? '',
    left: !(state.members[projectId] ?? []).some((member) => member.userId === id),
  }
}

export function toStatement(state: AppState, projectId: string, statement: Statement): SummaryStatement {
  return {
    id: statement.id,
    group: statement.group,
    text: fullText(statement.text),
    source: statement.source,
    conversationNumber: statement.conversationNumber,
    saidBy: statement.saidBy.map((id) => personOf(state, projectId, id)),
    version: statement.version,
    confirmedByName: statement.confirmedBy ? personOf(state, projectId, statement.confirmedBy).name : null,
    confirmedAt: statement.confirmedAt ?? null,
    // Burak's read only: an owner's read has no such field.
    ...(viewerOf(state).role === 'consultant' ? { sources: sourceMessages(state, projectId, statement.sources) } : {}),
    reactions: statement.reactions.map((reaction) => ({
      person: personOf(state, projectId, reaction.personId),
      kind: reaction.kind,
      correction: reaction.correction
        ? {
            text: reaction.correction.text,
            language: reaction.correction.lang,
            ...(reaction.correction.translation ? { translation: reaction.correction.translation } : {}),
          }
        : null,
      earlierText:
        reaction.version === statement.version || !statement.earlier[reaction.version]
          ? null
          : fullText(statement.earlier[reaction.version]),
    })),
  }
}

// Oldest first, as the API gives them.
export function readSummary(state: AppState, projectId: string): SummaryStatement[] {
  return roomFor(state, projectId).statements.map((statement) => toStatement(state, projectId, statement))
}

export function readStatement(state: AppState, projectId: string, statementId: string): SummaryStatement {
  const found = roomFor(state, projectId).statements.find((statement) => statement.id === statementId)
  if (!found) throw new ApiError(404, null)
  return toStatement(state, projectId, found)
}

function change(
  state: AppState,
  projectId: string,
  statementId: string,
  apply: (statement: Statement, room: Room) => Statement,
  room: Room,
): AppState {
  const statement = room.statements.find((entry) => entry.id === statementId)
  if (!statement) throw new ApiError(404, null)
  const next = apply(statement, room)
  return {
    ...state,
    rooms: {
      ...state.rooms,
      [projectId]: { ...room, statements: room.statements.map((entry) => (entry === statement ? next : entry)) },
    },
  }
}

// An owner's answer on an Early statement, or its removal (kind null).
export function react(
  state: AppState,
  projectId: string,
  statementId: string,
  version: number,
  kind: SummaryKind | null,
  correction?: string,
): AppState {
  const room = ownerRoom(state, projectId)
  const viewer = viewerOf(state)
  const clean = correction?.trim()
  if (kind === null && correction !== undefined) throw new ApiError(400, 'invalid_request')
  if (!Number.isInteger(version) || version < 1) throw new ApiError(400, 'invalid_request')
  // A blank correction is no correction, as the API treats it.
  if (clean && (clean.length > MAX_SUMMARY_TEXT || kind !== 'notRight')) throw new ApiError(400, 'invalid_request')
  return change(state, projectId, statementId, (statement) => {
    if (statement.group !== 'early') throw new ApiError(409, 'not_early')
    if (statement.version !== version) throw new ApiError(409, 'statement_changed')
    const others = statement.reactions.filter((reaction) => reaction.personId !== viewer.id)
    if (kind === null) return { ...statement, reactions: others }
    const mine: Reaction = {
      personId: viewer.id,
      kind,
      version: statement.version,
      ...(clean ? { correction: { lang: viewer.language as Lang, text: clean } } : {}),
    }
    // An answer given again keeps its place in the list.
    const at = statement.reactions.findIndex((reaction) => reaction.personId === viewer.id)
    const reactions = [...statement.reactions]
    if (at === -1) reactions.push(mine)
    else reactions[at] = mine
    return { ...statement, reactions }
  }, room)
}

export function confirm(state: AppState, projectId: string, statementId: string, now: Date): AppState {
  const room = consultantRoom(state, projectId)
  return change(state, projectId, statementId, (statement) => {
    if (statement.group !== 'early') throw new ApiError(409, 'not_early')
    return { ...statement, group: 'confirmed', confirmedBy: state.viewAs, confirmedAt: now.toISOString() }
  }, room)
}

export function remove(state: AppState, projectId: string, statementId: string): AppState {
  const room = consultantRoom(state, projectId)
  if (!room.statements.some((statement) => statement.id === statementId)) throw new ApiError(404, null)
  return {
    ...state,
    rooms: {
      ...state.rooms,
      [projectId]: { ...room, statements: room.statements.filter((statement) => statement.id !== statementId) },
    },
  }
}

function cleanTexts(text: Bilingual | undefined): Bilingual {
  const clean = {} as Bilingual
  for (const lang of LANGS) {
    const value = text?.[lang]?.trim() ?? ''
    if (!value) throw new ApiError(400, 'text_required')
    if (value.length > MAX_SUMMARY_TEXT) throw new ApiError(400, 'text_too_long')
    clean[lang] = value
  }
  return clean
}

// Every id is an owner of this project now.
function checkOwners(state: AppState, projectId: string, ids: string[]) {
  for (const id of ids) {
    const isOwner =
      state.people[id]?.role === 'owner' && (state.members[projectId] ?? []).some((member) => member.userId === id)
    if (!isOwner) throw new ApiError(400, 'unknown_speaker')
  }
}

// The active conversation, else the latest, else none.
const conversationOf = (room: Room): number | null =>
  activeOf(room)?.number ?? room.conversations.reduce<number | null>((n, c) => Math.max(n ?? 0, c.number), null)

// A queue proposal rewords a statement (and may move it from open to early): a new version, with
// the old words kept for the answers given to them. It never confirms.
export function reword(statement: Statement, text: Text, group: 'early' | 'open'): Statement {
  return {
    ...statement,
    group,
    text,
    version: statement.version + 1,
    earlier: { ...statement.earlier, [statement.version]: statement.text },
  }
}

// A queue proposal approved as a new statement, from the discussion.
export function proposed(id: string, room: Room, group: 'early' | 'open', text: Text): Statement {
  return {
    id,
    group,
    text,
    reactions: [],
    source: 'discussion',
    conversationNumber: conversationOf(room),
    saidBy: [],
    version: 1,
    earlier: {},
    sources: [],
  }
}

// The new statement gets the demo's next id; `seq` moves on by one.
export function add(state: AppState, projectId: string, input: SummaryInput): AppState {
  const room = consultantRoom(state, projectId)
  if (input.group !== 'early' && input.group !== 'open') throw new ApiError(400, 'invalid_request')
  const text = cleanTexts(input.text)
  const saidBy = [...new Set(input.saidBy ?? [])]
  checkOwners(state, projectId, saidBy)
  const statement: Statement = {
    id: `s${state.seq}`,
    group: input.group,
    text,
    reactions: [],
    source: input.source,
    conversationNumber: conversationOf(room),
    saidBy,
    version: 1,
    earlier: {},
    sources: [],
  }
  return {
    ...state,
    seq: state.seq + 1,
    rooms: { ...state.rooms, [projectId]: { ...room, statements: [...room.statements, statement] } },
  }
}

// Burak's edit. A Confirmed statement stays Confirmed and takes no group; new words are a new
// version, and the old ones are kept for the answers given to them. Editing confirmed words
// is Burak confirming the new ones.
export function edit(state: AppState, projectId: string, statementId: string, input: SummaryInput, now: Date): AppState {
  const room = consultantRoom(state, projectId)
  const text = cleanTexts(input.text)
  if (input.group !== undefined && input.group !== 'early' && input.group !== 'open') {
    throw new ApiError(400, 'invalid_request')
  }
  return change(state, projectId, statementId, (statement) => {
    if (input.group !== undefined && statement.group === 'confirmed') throw new ApiError(409, 'cannot_change_group')
    let next: Statement = { ...statement, source: input.source }
    if (input.group !== undefined) next = { ...next, group: input.group }
    const old = fullText(statement.text)
    if (LANGS.some((lang) => old[lang] !== text[lang])) {
      next = {
        ...next,
        text,
        version: statement.version + 1,
        earlier: { ...statement.earlier, [statement.version]: old },
        ...(statement.group === 'confirmed' ? { confirmedBy: state.viewAs, confirmedAt: now.toISOString() } : {}),
      }
    }
    if (input.saidBy !== undefined) {
      const wanted = [...new Set(input.saidBy)]
      // Only a newly named person must be an owner now; one who has since left may stay named.
      checkOwners(state, projectId, wanted.filter((id) => !statement.saidBy.includes(id)))
      next = { ...next, saidBy: wanted }
    }
    return next
  }, room)
}
