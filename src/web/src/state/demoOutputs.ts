// The demo's side of the idea page's job flow and similar businesses: pure functions on the demo
// state, like demoSummary.ts, that refuse as OutputEndpoints.cs does so the editor cannot tell the
// two apart. Only the demo build includes this file.
import { ApiError } from '../api/client'
import type { JobFlowStep } from '../projects/types'
import type { OutputContents, OutputKind, SavedOutput } from './context'
import { consultantRoom } from './demoRoom'
import { fullText } from './demoSummary'
import { cleanOutput, guideChoices, jobFlowFrom, latestOf, sameContent, stepsOf, validateOutput } from './outputRules'
import type { AppState, Room } from './types'

// Burak's read. An owner is refused (403) and a project that is not theirs is a 404.
export function readOutput<K extends OutputKind>(
  state: AppState,
  projectId: string,
  kind: K,
  conversation?: number,
): SavedOutput<K> | null {
  return latestOf(consultantRoom(state, projectId).outputs, kind, conversation)
}

// Adds a version when the content differs from the latest one; the same content writes nothing.
function withVersion<K extends OutputKind>(room: Room, kind: K, content: OutputContents[K], now: Date): Room {
  const latest = latestOf(room.outputs, kind)
  const same =
    kind === 'nextGuide'
      ? latestOf(room.outputs, kind, (content as OutputContents['nextGuide']).conversationNumber)
      : latest
  if (same && sameContent(same.content, content)) return room
  const added: SavedOutput<K> = { number: (latest?.number ?? 0) + 1, content, createdAt: now.toISOString() }
  return { ...room, outputs: { ...room.outputs, [kind]: [...room.outputs[kind], added] } }
}

// Burak's save: refused as the API refuses (400 for content that breaks a rule), otherwise a new
// version, or none when nothing changed. The job flow's steps follow the latest version.
export function saveOutput<K extends OutputKind>(
  state: AppState,
  projectId: string,
  kind: K,
  content: OutputContents[K],
  now: Date,
): AppState {
  const room = consultantRoom(state, projectId)
  if (Object.keys(validateOutput(kind, content)).length > 0) throw new ApiError(400, 'invalid_request')
  const clean = cleanOutput(kind, content)
  if (kind === 'nextGuide') {
    const wanted = (clean as OutputContents['nextGuide']).conversationNumber
    if (!guideChoices(room.conversations).some((choice) => choice.number === wanted)) {
      throw new ApiError(409, 'conversation_not_active')
    }
  }
  let next = withVersion(room, kind, clean, now)
  if (kind === 'jobFlow' && next !== room) {
    next = { ...next, jobFlow: stepsOf(clean as OutputContents['jobFlow']) }
  }
  return next === room ? state : { ...state, rooms: { ...state.rooms, [projectId]: next } }
}

// The queue's job-flow changes edit the steps; the result is also kept as a version. A text typed
// in one language only shows in the other too, as everywhere in the demo. A result that breaks a
// rule of the API is not kept as a version (the steps still change).
export function withSteps(room: Room, steps: JobFlowStep[], now: Date): Room {
  const changed = { ...room, jobFlow: steps }
  const content = jobFlowFrom(steps.map((step) => ({ ...step, who: fullText(step.who), what: fullText(step.what) })))
  if (Object.keys(validateOutput('jobFlow', content)).length > 0) return changed
  return withVersion(changed, 'jobFlow', cleanOutput('jobFlow', content), now)
}
