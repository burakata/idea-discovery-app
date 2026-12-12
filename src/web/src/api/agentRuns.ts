// The private specialists' runs from the API, all Burak's: what comes back is checked where it
// comes in (docs/engineering.md section 7). A run with no id, an unknown role or state, or a
// finished result that is not the agreed shape is left out, and so is a source or an evidence
// line that is not usable: nothing unchecked is shown as something Burak can act on. Every text is
// model text and stays a plain string. The routes are in SpecialistEndpoints.cs.
import { isLang } from '../languages'
import type {
  AgentResult,
  AgentRole,
  AgentRun,
  AgentRunState,
  AgentSource,
  DraftableKind,
  DraftBasis,
  DraftFailure,
  ReviewerResult,
  SpecialistResult,
  DraftResult,
} from '../state/context'
import { splitPurpose, type ReviewerFocus } from '../state/facilitator'
import { ApiError, type ApiClient } from './client'
import { outputReaders, outputSlugs } from './outputs'

type Row = Record<string, unknown>

const roles: readonly AgentRole[] = ['clarity_reviewer', 'domain_specialist', 'summary_editor', 'visual_mapper']
const draftable: readonly DraftableKind[] = ['jobFlow', 'similarBusinesses', 'ideaSnapshot', 'nextGuide']
const states: readonly AgentRunState[] = ['queued', 'drafting', 'done', 'failed']
const failures: readonly DraftFailure[] = ['cap_reached', 'error', 'timeout', 'invalid_output', 'max_tokens']
const sourceRoles: readonly AgentSource['role'][] = ['owner', 'consultant', 'assistant', 'former participant']
const ambiguityKinds = ['disagreement', 'exception', 'own_correction', 'background'] as const
const actionKinds = ['question', 'recap', 'acknowledge', 'none'] as const

const isRow = (value: unknown): value is Row => !!value && typeof value === 'object' && !Array.isArray(value)
const text = (value: unknown): string | null => (typeof value === 'string' && value.trim() !== '' ? value : null)
const textOrNull = (value: unknown): string | null => (value == null ? null : text(value))

function toReviewer(r: Row): ReviewerResult | null {
  const finding = text(r.finding)
  const why = text(r.why)
  if (!finding || !why || !Array.isArray(r.evidence)) return null
  const evidence: ReviewerResult['evidence'] = []
  for (const line of r.evidence) {
    if (!isRow(line) || typeof line.message !== 'number' || !text(line.point)) return null
    evidence.push({ message: line.message, point: line.point as string })
  }

  let ambiguity: ReviewerResult['ambiguity'] = null
  if (r.ambiguity != null) {
    const raw = r.ambiguity
    if (!isRow(raw)) return null
    const kind = ambiguityKinds.find((k) => k === raw.kind)
    const said = text(raw.text)
    if (!kind || !said) return null
    ambiguity = { kind, text: said }
  }

  const action = r.nextAction
  if (!isRow(action)) return null
  const kind = actionKinds.find((k) => k === action.kind)
  const when = action.when === 'now' || action.when === 'later' ? action.when : null
  const rawLanguage = action.language
  if (!kind || !when || (rawLanguage != null && !isLang(rawLanguage))) return null
  const language = isLang(rawLanguage) ? rawLanguage : null
  return {
    role: 'clarity_reviewer',
    finding,
    evidence,
    ambiguity,
    interviewerIssue: textOrNull(r.interviewerIssue),
    nextAction: { kind, text: textOrNull(action.text), language, when },
    why,
    caution: textOrNull(r.caution),
  }
}

function toSpecialist(r: Row): SpecialistResult | null {
  const explanation = text(r.explanation)
  const question = text(r.question)
  if (!explanation || !question || !isLang(r.language)) return null
  return { role: 'domain_specialist', explanation, question, language: r.language }
}

// The output named by the API's route name, when it is one the AI drafts.
export const toDraftableKind = (value: unknown): DraftableKind | null =>
  draftable.find((kind) => outputSlugs[kind] === value) ?? null

export function toDraftBasis(r: Row): DraftBasis | null {
  if (!Array.isArray(r.said) || !Array.isArray(r.inferred) || !Array.isArray(r.open)) return null
  const said: DraftBasis['said'] = []
  for (const line of r.said) {
    if (!isRow(line) || typeof line.message !== 'number' || !text(line.point)) return null
    said.push({ message: line.message, point: line.point as string })
  }
  const lines = (list: unknown[]) => list.filter((entry): entry is string => text(entry) !== null)
  return { said, inferred: lines(r.inferred), open: lines(r.open) }
}

function toDraftResult(r: Row): DraftResult | null {
  const output = toDraftableKind(r.output)
  const basis = toDraftBasis(r)
  const content = output ? outputReaders[output](r.content) : null
  return output && basis && content ? { role: 'draft', output, content, ...basis } : null
}

function toResult(role: AgentRole, value: unknown): AgentResult | null {
  if (!isRow(value)) return null
  if (role === 'summary_editor' || role === 'visual_mapper' || value.output !== undefined) return toDraftResult(value)
  return role === 'clarity_reviewer' ? toReviewer(value) : toSpecialist(value)
}

export function toSource(value: unknown): AgentSource | null {
  if (!isRow(value)) return null
  const role = sourceRoles.find((entry) => entry === value.role)
  if (typeof value.number !== 'number' || !role || typeof value.text !== 'string') return null
  return { number: value.number, writer: typeof value.writer === 'string' ? value.writer : '', role, text: value.text }
}

export function toAgentRun(value: unknown): AgentRun | null {
  if (!isRow(value)) return null
  if (typeof value.id !== 'string' || value.id === '') return null
  const role = roles.find((entry) => entry === value.role)
  const state = states.find((entry) => entry === value.state)
  const askedBy = value.trigger === 'consultant' || value.trigger === 'lead' ? value.trigger : null
  if (!role || !state || !askedBy) return null
  // A finished run whose result cannot be read is left out, not shown empty.
  const result = state === 'done' ? toResult(role, value.result) : null
  if (state === 'done' && !result) return null
  const context = isRow(value.context) ? value.context : {}
  return {
    id: value.id,
    role,
    askedBy,
    // The assistant's own purpose is its reason, never one of Burak's focuses.
    ...(askedBy === 'lead' ? { purpose: textOrNull(value.purpose), focus: null } : splitPurpose(role, textOrNull(value.purpose))),
    ...(role === 'summary_editor' || role === 'visual_mapper' || typeof value.output === 'string'
      ? {
          output: toDraftableKind(value.output),
          outputConversation: typeof value.outputConversation === 'number' ? value.outputConversation : null,
        }
      : {}),
    conversationNumber: typeof value.conversation === 'number' ? value.conversation : 0,
    state,
    failureReason:
      state !== 'failed'
        ? null
        : failures.includes(value.failureReason as DraftFailure)
          ? (value.failureReason as DraftFailure)
          : 'error',
    stale: value.stale === true,
    context: {
      firstMessage: typeof context.firstMessage === 'number' ? context.firstMessage : 0,
      lastMessage: typeof context.lastMessage === 'number' ? context.lastMessage : 0,
      leftOut: typeof context.leftOut === 'number' ? context.leftOut : 0,
      summaryIncluded: context.summaryIncluded === true,
      instructionsVersion: typeof context.instructionsVersion === 'number' ? context.instructionsVersion : null,
    },
    result,
    sources: Array.isArray(value.sources)
      ? value.sources.map(toSource).filter((source): source is AgentSource => source !== null)
      : [],
    createdAt: typeof value.createdAt === 'string' ? value.createdAt : '',
    updatedAt: typeof value.updatedAt === 'string' ? value.updatedAt : '',
  }
}

export function toAgentRuns(body: unknown): AgentRun[] {
  if (!isRow(body) || !Array.isArray(body.runs)) throw new ApiError(502, null)
  return body.runs.map(toAgentRun).filter((run): run is AgentRun => run !== null)
}

export function createAgentRunApi(api: ApiClient) {
  const id = encodeURIComponent
  const base = (projectId: string) => `/consultant/projects/${id(projectId)}/agent-runs`
  return {
    async list(projectId: string): Promise<AgentRun[]> {
      return toAgentRuns(await api.get<unknown>(base(projectId)))
    },

    // The 202 answer is not read: the list shows the run. The topic goes with the Domain Specialist only.
    async ask(projectId: string, role: AgentRole, topic?: string, focus?: ReviewerFocus): Promise<void> {
      await api.post(base(projectId), role === 'domain_specialist' ? { role, topic } : focus ? { role, focus } : { role })
    },

    // A 404 on the run says the run is gone, not the project: Burak stays.
    async sendToQueue(projectId: string, runId: string): Promise<void> {
      await api.post(`${base(projectId)}/${id(runId)}/to-queue`, undefined, { expectMissing: true })
    },
  }
}
