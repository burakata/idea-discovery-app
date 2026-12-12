// The demo's side of the private specialists: pure functions on the demo state, like
// demoProposals.ts, that refuse as SpecialistEndpoints.cs does (same status and code). The run is
// simulated: nobody reads the discussion, a sample answer is built from the conversation's real
// message numbers. Only the demo build includes this file.
import { ApiError } from '../api/client'
import { DEFAULT_LANG, otherLang, type Lang } from '../languages'
import { fill } from '../strings'
import { demoConsultant } from '../strings/demo'
import type { AgentResult, AgentRole, AgentRun, AgentSource } from './context'
import { isReviewerFocus, splitPurpose, type ReviewerFocus } from './facilitator'
import { MAX_TOPIC_LENGTH, suggestedText as suggestedTextOf } from './specialistRules'
import { citedSources, finishEditorRun } from './demoOutputDrafts'
import { activeOf, messageDrafts } from './demoRoom'
import type { AppState, DemoAgentRun, DemoConversation, MessageDraft, Room } from './types'

// The simulated run takes this long, so "working" is seen once.
export const DEMO_AGENT_RUN_MS = 1500

const sample = demoConsultant.queue.specialistSample

function consultantRoom(state: AppState, projectId: string): Room {
  const room = state.rooms[projectId]
  if (!room) throw new ApiError(404, null)
  if (state.people[state.viewAs].role !== 'consultant') throw new ApiError(403, null)
  return room
}

// The conversation a run reads: the active one, else the latest.
const conversationOf = (room: Room): DemoConversation | undefined =>
  activeOf(room) ?? [...room.conversations].sort((a, b) => b.number - a.number)[0]

const isOpen = (run: DemoAgentRun) => run.state === 'queued' || run.state === 'drafting'

function sourcesOf(state: AppState, conversation: DemoConversation | undefined, result: AgentResult | null): AgentSource[] {
  if (!conversation || result?.role !== 'clarity_reviewer') return []
  return result.evidence.flatMap(({ message }) => {
    const found = conversation.messages[message - 1]
    if (!found || found.authorId === 'assistant') return []
    const writer = state.people[found.authorId]
    return [{ number: message, writer: writer?.name ?? '', role: writer?.role === 'consultant' ? 'consultant' as const : 'owner' as const, text: found.text }]
  })
}

export function readRuns(state: AppState, projectId: string): AgentRun[] {
  const room = consultantRoom(state, projectId)
  return [...room.agentRuns].reverse().slice(0, 20).map((run) => {
    const conversation = room.conversations.find((entry) => entry.number === run.conversationNumber)
    const newer = (conversation?.messages ?? []).slice(run.readUpTo).some((message) => message.authorId !== 'assistant')
    return {
      id: run.id,
      role: run.role,
      askedBy: run.askedBy ?? 'consultant',
      ...(run.askedBy ? { purpose: run.purpose, focus: null } : splitPurpose(run.role, run.purpose)),
      ...(run.role === 'summary_editor'
        ? { output: run.output ?? null, outputConversation: run.outputConversation ?? null }
        : {}),
      conversationNumber: run.conversationNumber,
      state: run.state,
      failureReason: run.failureReason,
      stale: run.state === 'done' && newer,
      context: {
        firstMessage: run.readUpTo > 0 ? 1 : 0,
        lastMessage: run.readUpTo,
        leftOut: 0,
        summaryIncluded: run.role === 'clarity_reviewer',
        instructionsVersion: null,
      },
      result: run.result,
      sources:
        run.result?.role === 'summary_editor'
          ? citedSources(state, room, run.conversationNumber, run.result.said)
          : sourcesOf(state, conversation, run.result),
      createdAt: run.createdAt,
      updatedAt: run.updatedAt,
    }
  })
}

// Asking works in every AI mode and on a finished discussion. The topic is required for the Domain
// Specialist and refused for the reviewer, as the API does (400 invalid).
export function startRun(
  state: AppState,
  projectId: string,
  role: AgentRole,
  topic: string | undefined,
  now: Date,
  focus?: ReviewerFocus,
): AppState {
  const room = consultantRoom(state, projectId)
  // The Summary Editor is asked for through startEditorRun, with the output it drafts.
  if (role === 'summary_editor') throw new ApiError(400, 'invalid')
  let purpose: string | null = null
  if (role === 'domain_specialist') {
    purpose = topic?.trim() ?? ''
    if (!purpose || purpose.length > MAX_TOPIC_LENGTH || focus !== undefined) throw new ApiError(400, 'invalid')
  } else if (topic !== undefined) throw new ApiError(400, 'invalid')
  else if (focus !== undefined) {
    // A focus belongs to the Clarity Reviewer and is kept as the run's purpose, as the API does.
    if (!isReviewerFocus(focus)) throw new ApiError(400, 'invalid')
    purpose = focus
  }
  const conversation = conversationOf(room)
  if (!conversation) throw new ApiError(409, 'no_conversation')
  if (room.agentRuns.some((run) => run.role === role && isOpen(run))) throw new ApiError(409, 'run_in_progress')
  const run: DemoAgentRun = {
    id: `ar${state.seq}`,
    role,
    purpose,
    conversationNumber: conversation.number,
    state: 'drafting',
    failureReason: null,
    readUpTo: conversation.messages.length,
    result: null,
    createdAt: now.toISOString(),
    updatedAt: now.toISOString(),
  }
  return {
    ...state,
    seq: state.seq + 1,
    rooms: { ...state.rooms, [projectId]: { ...room, agentRuns: [...room.agentRuns, run] } },
  }
}

// The sample answer, built from what the conversation holds: the newest owner messages' numbers.
function sampleResult(state: AppState, run: DemoAgentRun, room: Room): AgentResult {
  const conversation = room.conversations.find((entry) => entry.number === run.conversationNumber)
  const owners = (conversation?.messages ?? [])
    .slice(0, run.readUpTo)
    .map((message, at) => ({ message, number: at + 1 }))
    .filter(({ message }) => state.people[message.authorId]?.role === 'owner')
  const newest = owners[owners.length - 1]
  const language: Lang = newest ? state.people[newest.message.authorId].language : DEFAULT_LANG
  const question = sample.question[language] ?? sample.question[otherLang(language)]
  if (run.role === 'domain_specialist') {
    return {
      role: 'domain_specialist',
      explanation: fill(sample.explanation, { topic: run.purpose ?? '' }),
      question,
      language,
    }
  }
  return {
    role: 'clarity_reviewer',
    finding: newest ? sample.finding : sample.empty,
    evidence: owners.slice(-2).map(({ number }) => ({ message: number, point: sample.point })),
    ambiguity: null,
    interviewerIssue: null,
    nextAction: newest
      ? { kind: 'question', text: question, language, when: 'now' }
      : { kind: 'none', text: null, language: null, when: 'later' },
    why: sample.why,
    caution: null,
  }
}

// The assistant's simulated private consult: with Burak's switch on, a draft written in Review mode
// comes with a finished Clarity Reviewer run that the assistant asked for itself. Nobody reads the
// discussion in the demo; the answer is the same sample as any simulated run.
export function consultFor(state: AppState, roomId: string, room: Room, draft: MessageDraft): { room: Room; draft: MessageDraft } {
  const conversation = activeOf(room)
  if (state.texts[roomId]?.leadMayConsult !== true || !conversation) return { room, draft }
  const at = new Date().toISOString()
  const run: DemoAgentRun = {
    id: `ar${state.seq}c`,
    role: 'clarity_reviewer',
    askedBy: 'lead',
    purpose: sample.consultReason,
    conversationNumber: conversation.number,
    state: 'done',
    failureReason: null,
    readUpTo: conversation.messages.length,
    result: null,
    createdAt: at,
    updatedAt: at,
  }
  const done = { ...run, result: sampleResult(state, run, room) }
  return {
    room: { ...room, agentRuns: [...(room.agentRuns ?? []), done] },
    draft: { ...draft, consult: { runId: done.id, role: done.role } },
  }
}

// The simulated run ends. Nothing to finish when none is being written.
export function finishRun(state: AppState, projectId: string, runId: string): AppState {
  const room = state.rooms[projectId]
  const run = room?.agentRuns.find((entry) => entry.id === runId)
  if (!room || !run || !isOpen(run)) return state
  const editor = run.role === 'summary_editor' ? finishEditorRun(state, room, run) : null
  const done: DemoAgentRun = { ...run, state: 'done', result: editor ? editor.result : sampleResult(state, run, room) }
  const changed = {
    ...room,
    agentRuns: room.agentRuns.map((entry) => (entry === run ? done : entry)),
    ...(editor ? { outputDrafts: editor.drafts } : {}),
  }
  return { ...state, rooms: { ...state.rooms, [projectId]: changed } }
}

// A run left unfinished by a reload ends at once, so the demo never waits on a timer that is gone.
export function finishAllRuns(state: AppState): AppState {
  return Object.entries(state.rooms).reduce(
    (next, [projectId, room]) =>
      (room.agentRuns ?? []).reduce((acc, run) => finishRun(acc, projectId, run.id), next),
    state,
  )
}

// The owner-facing words a finished run suggests (the rule is specialistRules.ts's) and their language.
export function suggestedText(run: DemoAgentRun): { text: string; language: Lang } | null {
  const text = suggestedTextOf(run)
  const result = run.result
  if (!text || !result || result.role === 'summary_editor') return null
  const language = result.role === 'domain_specialist' ? result.language : result.nextAction.language
  return { text, language: language ?? DEFAULT_LANG }
}

// Refuses as POST .../to-queue does: 404, not_active, ai_off, nothing_to_send, draft_open.
export function checkToQueue(state: AppState, projectId: string, runId: string): DemoAgentRun {
  const room = consultantRoom(state, projectId)
  const run = room.agentRuns.find((entry) => entry.id === runId)
  if (!run) throw new ApiError(404, null)
  const active = activeOf(room)
  if (!active || active.number !== run.conversationNumber) throw new ApiError(409, 'not_active')
  if (active.aiMode === 'off') throw new ApiError(409, 'ai_off')
  if (!suggestedText(run)) throw new ApiError(409, 'nothing_to_send')
  if (messageDrafts(room).length > 0) throw new ApiError(409, 'draft_open')
  return run
}

// The draft: ready, in the queue, waiting for Burak like any other. It needs no scripted line.
export function sendToQueue(state: AppState, projectId: string, runId: string): AppState {
  const run = checkToQueue(state, projectId, runId)
  const room = state.rooms[projectId]
  const suggestion = suggestedText(run)!
  const draft: MessageDraft = {
    id: `q${state.seq}`,
    kind: 'message',
    replyTo: state.viewAs,
    lang: suggestion.language,
    text: suggestion.text,
    fromSpecialist: true,
  }
  return {
    ...state,
    seq: state.seq + 1,
    rooms: { ...state.rooms, [projectId]: { ...room, queue: [...room.queue, draft] } },
  }
}
