// The demo's side of the AI's drafts of outputs: pure functions on the demo state that refuse as
// OutputDraftEndpoints.cs does. The run is simulated: nobody reads the discussion, a sample draft is
// made and labelled as such. Only the demo build includes this file.
import { ApiError } from '../api/client'
import { demoConsultant } from '../strings/demo'
import type {
  AgentSource,
  DraftableKind,
  DraftContent,
  DraftResult,
  OutputDraft,
} from './context'
import { saveOutput } from './demoOutputs'
import { activeOf, consultantRoom } from './demoRoom'
import { blankOutput, guideChoices, latestOf, validateOutput } from './outputRules'
import { draftRoles, MAX_FOCUS_LENGTH } from './specialistRules'
import type { AppState, DemoAgentRun, DemoOutputDraft, Room } from './types'

const sample = demoConsultant.queue.editorSample

const withRoom = (state: AppState, projectId: string, change: Partial<Room>): AppState => ({
  ...state,
  rooms: { ...state.rooms, [projectId]: { ...state.rooms[projectId], ...change } },
})

// Asking works in every AI mode and on a finished discussion.
export function startDraftRun(
  state: AppState,
  projectId: string,
  output: DraftableKind,
  conversation: number | undefined,
  now: Date,
  focus?: string,
): AppState {
  const room = consultantRoom(state, projectId)
  const role = draftRoles[output]
  const about = focus?.trim() || null
  if (about && (output !== 'similarBusinesses' || about.length > MAX_FOCUS_LENGTH)) throw new ApiError(400, 'invalid')
  if ((output === 'nextGuide') !== (conversation !== undefined)) throw new ApiError(400, 'invalid')
  const read = activeOf(room) ?? [...room.conversations].sort((a, b) => b.number - a.number)[0]
  if (!read) throw new ApiError(409, 'no_conversation')
  if (conversation !== undefined && !guideChoices(room.conversations).some((choice) => choice.number === conversation)) {
    throw new ApiError(409, 'conversation_not_active')
  }
  if (room.agentRuns.some((run) => run.role === role && (run.state === 'queued' || run.state === 'drafting'))) {
    throw new ApiError(409, 'run_in_progress')
  }
  const run: DemoAgentRun = {
    id: `ar${state.seq}`,
    role,
    purpose: about,
    output,
    outputConversation: conversation,
    conversationNumber: read.number,
    state: 'drafting',
    failureReason: null,
    readUpTo: read.messages.length,
    result: null,
    createdAt: now.toISOString(),
    updatedAt: now.toISOString(),
  }
  return { ...withRoom(state, projectId, { agentRuns: [...room.agentRuns, run] }), seq: state.seq + 1 }
}

// The simulated run ends: its sample result, and the draft that replaces one still waiting.
export function finishDraftRun(state: AppState, room: Room, run: DemoAgentRun): { result: DraftResult; drafts: DemoOutputDraft[] } {
  const output = run.output ?? 'ideaSnapshot'
  const conversationNumber = output === 'nextGuide' ? (run.outputConversation ?? run.conversationNumber) : null
  const conversation = room.conversations.find((entry) => entry.number === run.conversationNumber)
  const owners = (conversation?.messages ?? [])
    .slice(0, run.readUpTo)
    .map((message, at) => ({ message, number: at + 1 }))
    .filter(({ message }) => state.people[message.authorId]?.role === 'owner')
  const content: DraftContent =
    output === 'jobFlow'
      ? { steps: [sample.step] }
      : output === 'similarBusinesses'
        ? { cards: [sample.card] }
        : conversationNumber === null
          ? { text: sample.snapshot }
          : { conversationNumber, topic: sample.topic, questions: [sample.question] }
  const basis = {
    said: owners.slice(-2).map(({ number }) => ({ message: number, point: sample.point })),
    inferred: [sample.inferred],
    open: [sample.open],
  }
  const draft: DemoOutputDraft = {
    id: `d-${run.id}`,
    output,
    conversationNumber,
    content,
    ...basis,
    readConversation: run.conversationNumber,
    readUpTo: run.readUpTo,
    basedOn: latestOf(room.outputs, output, conversationNumber ?? undefined)?.number ?? 0,
    createdAt: run.createdAt,
  }
  const others = room.outputDrafts.filter(
    (entry) => entry.output !== output || entry.conversationNumber !== conversationNumber,
  )
  return { result: { role: 'draft', output, content, ...basis }, drafts: [...others, draft] }
}

// The owner and consultant messages the said lines cite.
export function citedSources(
  state: AppState,
  room: Room,
  conversationNumber: number,
  said: { message: number }[],
): AgentSource[] {
  const conversation = room.conversations.find((entry) => entry.number === conversationNumber)
  return said.flatMap(({ message }) => {
    const found = conversation?.messages[message - 1]
    if (!found || found.authorId === 'assistant') return []
    const writer = state.people[found.authorId]
    return [{ number: message, writer: writer?.name ?? '', role: writer?.role === 'consultant' ? 'consultant' as const : 'owner' as const, text: found.text }]
  })
}

// Newest first.
export function readOutputDrafts(state: AppState, projectId: string): OutputDraft[] {
  const room = consultantRoom(state, projectId)
  return [...room.outputDrafts].reverse().map(({ readConversation, readUpTo, basedOn, ...draft }) => ({
    ...draft,
    sources: citedSources(state, room, readConversation, draft.said),
    newMessages: room.conversations.some(
      (entry) =>
        entry.number >= readConversation &&
        entry.messages
          .slice(entry.number === readConversation ? readUpTo : 0)
          .some((message) => message.authorId !== 'assistant'),
    ),
    newerVersion: (latestOf(room.outputs, draft.output, draft.conversationNumber ?? undefined)?.number ?? 0) > basedOn,
  }))
}

function draftOf(room: Room, draftId: string): DemoOutputDraft {
  const draft = room.outputDrafts.find((entry) => entry.id === draftId)
  if (!draft) throw new ApiError(409, 'not_ready')
  return draft
}

const withoutDraft = (state: AppState, projectId: string, draftId: string): AppState =>
  withRoom(state, projectId, {
    outputDrafts: state.rooms[projectId].outputDrafts.filter((entry) => entry.id !== draftId),
  })

// Approving saves the version as Burak's own save does; it never empties an output or moves a guide.
export function approveOutputDraft(
  state: AppState,
  projectId: string,
  draftId: string,
  content: DraftContent,
  now: Date,
): AppState {
  const draft = draftOf(consultantRoom(state, projectId), draftId)
  const empty =
    blankOutput(content) || ('topic' in content && content.conversationNumber !== draft.conversationNumber)
  if (empty || Object.keys(validateOutput(draft.output, content as never)).length > 0) {
    throw new ApiError(400, 'invalid_request')
  }
  return withoutDraft(saveOutput(state, projectId, draft.output, content as never, now), projectId, draftId)
}

export function rejectOutputDraft(state: AppState, projectId: string, draftId: string): AppState {
  draftOf(consultantRoom(state, projectId), draftId)
  return withoutDraft(state, projectId, draftId)
}
