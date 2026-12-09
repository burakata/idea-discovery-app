// The demo's side of the Lead's summary suggestions: pure functions on the demo state, like
// demoSummary.ts, that refuse as SummaryProposalEndpoints.cs does (same status and code) so the
// screens cannot tell the two apart. The run itself is simulated: nobody reads the discussion, a
// short script of suggestions is found instead. Only the demo build includes this file.
import { ApiError } from '../api/client'
import { MAX_SUMMARY_TEXT } from '../api/summary'
import { LANGS } from '../languages'
import type { Bilingual } from '../projects/types'
import type { ProposalEdit, ProposalList, SummaryProposal } from './context'
import { activeOf, sourceMessages } from './demoRoom'
import { fullText, proposed, reword } from './demoSummary'
import type { AppState, Room, StatementProposal } from './types'

// The simulated run takes this long, so "writing" is seen once.
export const DEMO_RUN_MS = 1500

const viewerOf = (state: AppState) => state.people[state.viewAs]

// Burak's alone: an owner is refused (403) and holds no suggestion, whatever the room keeps.
function consultantRoom(state: AppState, projectId: string): Room {
  const room = state.rooms[projectId]
  if (!room) throw new ApiError(404, null)
  if (viewerOf(state).role !== 'consultant') throw new ApiError(403, null)
  return room
}

const proposalsOf = (room: Room): StatementProposal[] =>
  room.queue.filter((item): item is StatementProposal => item.kind === 'statement')

// The conversation a run reads: the active one, else the latest.
const conversationOf = (room: Room) => activeOf(room) ?? [...room.conversations].sort((a, b) => b.number - a.number)[0]

// A suggestion that rewords a statement which has since been removed is not shown, as it can no
// longer be approved.
function toProposal(state: AppState, projectId: string, room: Room, item: StatementProposal): SummaryProposal | null {
  const replaced = item.replaces ? room.statements.find((statement) => statement.id === item.replaces) : undefined
  if (item.replaces && !replaced) return null
  return {
    id: item.id,
    action: replaced ? 'reword' : 'add',
    group: item.group,
    text: fullText(item.text),
    statementId: replaced?.id ?? null,
    statementText: replaced ? fullText(replaced.text) : null,
    stale: false,
    sources: sourceMessages(state, projectId, item.messageIds),
  }
}

export function readProposals(state: AppState, projectId: string): ProposalList {
  const room = consultantRoom(state, projectId)
  return {
    run: room.proposalRun,
    proposals: proposalsOf(room)
      .map((item) => toProposal(state, projectId, room, item))
      .filter((proposal): proposal is SummaryProposal => proposal !== null),
  }
}

// Asking works in every AI mode, Off included, and when every conversation is finished. It needs a
// conversation to read, and one run at a time.
export function checkToAsk(state: AppState, projectId: string): void {
  const room = consultantRoom(state, projectId)
  if (!conversationOf(room)) throw new ApiError(409, 'no_conversation')
  if (room.proposalRun?.state === 'drafting') throw new ApiError(409, 'run_in_progress')
}

// A new run closes every suggestion still waiting; the run is then being written.
export function startRun(state: AppState, projectId: string, now: Date): AppState {
  checkToAsk(state, projectId)
  const room = state.rooms[projectId]
  return {
    ...state,
    seq: state.seq + 1,
    rooms: {
      ...state.rooms,
      [projectId]: {
        ...room,
        queue: room.queue.filter((item) => item.kind !== 'statement'),
        proposalRun: {
          id: `r${state.seq}`,
          state: 'drafting',
          failureReason: null,
          conversationNumber: conversationOf(room).number,
          createdAt: now.toISOString(),
        },
      },
    },
  }
}

// The simulated run ends: what the script holds becomes the waiting suggestions, and it holds
// nothing once used. Nothing to finish when no run is being written.
export function finishRun(state: AppState, projectId: string): AppState {
  const room = state.rooms[projectId]
  if (room?.proposalRun?.state !== 'drafting') return state
  return {
    ...state,
    seq: state.seq + room.suggestions.length,
    rooms: {
      ...state.rooms,
      [projectId]: {
        ...room,
        queue: [
          ...room.queue,
          // What the run "read" is the statement as it stands now, so an earlier edit does not refuse it.
          ...room.suggestions.map((item, at) => ({
            ...item,
            id: `${item.id}-${state.seq + at}`,
            readVersion: room.statements.find((statement) => statement.id === item.replaces)?.version,
          })),
        ],
        suggestions: [],
        proposalRun: { ...room.proposalRun, state: 'done' },
      },
    },
  }
}

// A run left unfinished by a reload ends at once, so the demo never waits on a timer that is gone.
export function finishAllRuns(state: AppState): AppState {
  return Object.keys(state.rooms).reduce((next, projectId) => finishRun(next, projectId), state)
}

function cleanText(text: Bilingual): Bilingual {
  const clean = {} as Bilingual
  for (const lang of LANGS) {
    const value = text[lang]?.trim() ?? ''
    if (!value) throw new ApiError(400, 'text_required')
    if (value.length > MAX_SUMMARY_TEXT) throw new ApiError(400, 'text_too_long')
    clean[lang] = value
  }
  return clean
}

// The suggestion Burak decides on; 409 when it is no longer waiting.
function waiting(room: Room, proposalId: string): StatementProposal {
  const found = proposalsOf(room).find((item) => item.id === proposalId)
  if (!found) throw new ApiError(409, 'not_ready')
  return found
}

export function checkToReject(state: AppState, projectId: string, proposalId: string): void {
  waiting(consultantRoom(state, projectId), proposalId)
}

// Approving makes a statement through the same steps as Burak's own add or edit: an Early
// interpretation or an Open question, never Confirmed. A reword is a new version that keeps
// earlier answers; its sources are added to the statement's. A statement that was edited,
// confirmed or removed since the suggestion was written refuses (409 statement_changed).
export function approve(
  state: AppState,
  projectId: string,
  proposalId: string,
  edit?: ProposalEdit,
): { state: AppState; statementId: string } {
  const room = consultantRoom(state, projectId)
  const item = waiting(room, proposalId)
  const group = edit?.group ?? item.group
  if (group !== 'early' && group !== 'open') throw new ApiError(400, 'invalid_request')
  const text = edit?.text ? cleanText(edit.text) : fullText(item.text)

  // The owners among the people who wrote the source messages, as they are now.
  const authors = sourceMessages(state, projectId, item.messageIds)
    .filter((source) => source.authorRole === 'owner')
    .flatMap((source) =>
      room.conversations.flatMap((conversation) =>
        conversation.messages.filter((message) => message.id === source.messageId).map((message) => message.authorId),
      ),
    )
  const owners = [...new Set(authors)]
  const queue = room.queue.filter((entry) => entry.id !== item.id)

  if (item.replaces) {
    const statement = room.statements.find((entry) => entry.id === item.replaces)
    if (
      !statement ||
      statement.group === 'confirmed' ||
      (item.readVersion !== undefined && statement.version !== item.readVersion)
    ) {
      throw new ApiError(409, 'statement_changed')
    }
    const next = {
      ...reword(statement, text, group),
      saidBy: [...new Set([...statement.saidBy, ...owners])],
      sources: [...new Set([...statement.sources, ...item.messageIds])],
    }
    return {
      statementId: statement.id,
      state: {
        ...state,
        rooms: {
          ...state.rooms,
          [projectId]: {
            ...room,
            queue,
            statements: room.statements.map((entry) => (entry === statement ? next : entry)),
          },
        },
      },
    }
  }

  const statement = {
    ...proposed(`s${state.seq}`, room, group, text),
    saidBy: owners,
    sources: item.messageIds,
  }
  return {
    statementId: statement.id,
    state: {
      ...state,
      seq: state.seq + 1,
      rooms: { ...state.rooms, [projectId]: { ...room, queue, statements: [...room.statements, statement] } },
    },
  }
}
