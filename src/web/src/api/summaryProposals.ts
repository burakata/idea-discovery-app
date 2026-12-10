// The Lead's suggestions for the shared summary from the API, all Burak's: what comes back is
// checked where it comes in (docs/engineering.md section 7). A suggestion with no id, an unknown
// action or group, or text missing in a language is left out: it is never shown as something
// Burak can approve. The routes are in SummaryProposalEndpoints.cs.
import type {
  DraftFailure,
  ProposalEdit,
  ProposalList,
  ProposalRun,
  ProposalRunState,
  SummaryProposal,
} from '../state/context'
import { toBilingual, toSources, toStatement } from './summary'
import { ApiError, type ApiClient } from './client'

type Row = Record<string, unknown>

const runStates: readonly ProposalRunState[] = ['queued', 'drafting', 'done', 'failed']
const failures: readonly DraftFailure[] = ['cap_reached', 'error', 'timeout', 'invalid_output', 'max_tokens']

function toRun(value: unknown): ProposalRun | null {
  if (!value || typeof value !== 'object') return null
  const r = value as Row
  if (typeof r.id !== 'string' || r.id === '') return null
  if (!runStates.includes(r.state as ProposalRunState)) return null
  const state = r.state as ProposalRunState
  return {
    id: r.id,
    state,
    failureReason:
      state !== 'failed'
        ? null
        : failures.includes(r.failureReason as DraftFailure)
          ? (r.failureReason as DraftFailure)
          : 'error',
    conversationNumber: typeof r.conversationNumber === 'number' ? r.conversationNumber : 0,
    createdAt: typeof r.createdAt === 'string' ? r.createdAt : '',
  }
}

export function toProposal(value: unknown): SummaryProposal | null {
  if (!value || typeof value !== 'object') return null
  const p = value as Row
  if (typeof p.id !== 'string' || p.id === '') return null
  if (p.state !== 'ready') return null
  if (p.action !== 'add' && p.action !== 'reword') return null
  if (p.group !== 'early' && p.group !== 'open') return null
  const text = toBilingual(p.text)
  if (!text) return null
  const statementText = toBilingual(p.statementText)
  // A reword that does not name its statement cannot be shown against it.
  if (p.action === 'reword' && (typeof p.statementId !== 'string' || !statementText)) return null
  return {
    id: p.id,
    action: p.action,
    group: p.group,
    text,
    statementId: typeof p.statementId === 'string' ? p.statementId : null,
    statementText,
    stale: p.stale === true,
    sources: toSources(p.sources),
  }
}

export function toProposalList(body: unknown): ProposalList {
  const b = body as Row | null
  if (!b || typeof b !== 'object' || !Array.isArray(b.proposals)) throw new ApiError(502, null)
  return {
    run: toRun(b.run),
    proposals: b.proposals.map(toProposal).filter((proposal): proposal is SummaryProposal => proposal !== null),
  }
}

export function createSummaryProposalApi(api: ApiClient) {
  const id = encodeURIComponent
  const base = (projectId: string) => `/consultant/projects/${id(projectId)}/summary-proposals`
  // A 404 on one suggestion says that suggestion is gone, not the project: Burak stays.
  const one = { expectMissing: true }
  return {
    async list(projectId: string): Promise<ProposalList> {
      return toProposalList(await api.get<unknown>(base(projectId)))
    },

    // The 202 answer is not read: the list shows the run.
    async ask(projectId: string): Promise<void> {
      await api.post(base(projectId))
    },

    // What Burak left alone is left out of the request, so it goes as the Lead wrote it.
    async approve(projectId: string, proposalId: string, edit?: ProposalEdit) {
      const body = {
        ...(edit?.text ? { text: edit.text } : {}),
        ...(edit?.group ? { group: edit.group } : {}),
      }
      const statement = toStatement(await api.post<unknown>(`${base(projectId)}/${id(proposalId)}/approve`, body, one))
      if (!statement) throw new ApiError(502, null)
      return statement
    },

    async reject(projectId: string, proposalId: string): Promise<void> {
      await api.post(`${base(projectId)}/${id(proposalId)}/reject`, undefined, one)
    },
  }
}
