// The AI assistant's drafts from the API, all Burak's: what comes back is checked where
// it comes in (docs/engineering.md section 7). Owners never reach these routes.
import { DEFAULT_LANG, isLang } from '../languages'
import type { Bilingual } from '../projects/types'
import type { Draft, DraftFailure, DraftState } from '../state/context'
import { cleanOptions } from '../state/questionRules'
import { isLeadCommand, type LeadCommand } from '../state/facilitator'
import type { ApiClient } from './client'

type Row = Record<string, unknown>

const states: readonly DraftState[] = ['queued', 'drafting', 'ready', 'no_reply', 'failed', 'approved', 'rejected', 'closed', 'published']
const failures: readonly DraftFailure[] = ['cap_reached', 'error', 'timeout', 'invalid_output', 'max_tokens']

// A row without an id or a state this client knows is left out: it is never shown as something
// Burak can approve. An unknown failure reason is shown as a plain error.
export function toDraft(row: unknown): Draft | null {
  if (!row || typeof row !== 'object') return null
  const d = row as Row
  if (typeof d.id !== 'string' || d.id === '') return null
  if (typeof d.state !== 'string' || !states.includes(d.state as DraftState)) return null
  const state = d.state as DraftState
  const options = cleanOptions(d.options)
  return {
    id: d.id,
    conversationNumber: typeof d.conversationNumber === 'number' ? d.conversationNumber : 0,
    state,
    text: typeof d.text === 'string' ? d.text : '',
    language: isLang(d.language) ? d.language : DEFAULT_LANG,
    trigger:
      d.trigger === 'consultant' || d.trigger === 'mention' || d.trigger === 'specialist' ? d.trigger : 'owner_message',
    // Only on a draft Burak asked for with a command; the others have none.
    ...(isLeadCommand(d.command) ? { command: d.command } : {}),
    answersMessageId: typeof d.answersMessageId === 'string' ? d.answersMessageId : null,
    stale: d.stale === true,
    failureReason:
      state !== 'failed'
        ? null
        : failures.includes(d.failureReason as DraftFailure)
          ? (d.failureReason as DraftFailure)
          : 'error',
    translation: null,
    ...(typeof d.consultRunId === 'string' && (d.consultRole === 'clarity_reviewer' || d.consultRole === 'domain_specialist')
      ? { consult: { runId: d.consultRunId, role: d.consultRole } }
      : {}),
    createdAt: typeof d.createdAt === 'string' ? d.createdAt : '',
    ...(options ? { options } : {}),
  }
}

export function toDrafts(rows: unknown): Draft[] {
  if (!Array.isArray(rows)) return []
  return rows.map(toDraft).filter((draft): draft is Draft => draft !== null)
}

export function createDraftApi(api: ApiClient) {
  const id = encodeURIComponent
  const base = (projectId: string) => `/consultant/projects/${id(projectId)}`
  return {
    async list(projectId: string): Promise<Draft[]> {
      return toDrafts(await api.get<unknown>(`${base(projectId)}/drafts`))
    },

    // The 202 answer is not read: the list shows the new draft.
    async ask(projectId: string, number: number, command?: LeadCommand): Promise<void> {
      await api.post(`${base(projectId)}/conversations/${number}/lead`, command ? { command } : undefined)
    },

    // Burak's edit goes as `text` and `options`; what is left out is posted as it was written.
    async approve(projectId: string, draftId: string, text?: string, options?: Bilingual[] | null): Promise<void> {
      await api.post(`${base(projectId)}/drafts/${id(draftId)}/approve`, {
        ...(text === undefined ? {} : { text }),
        ...(options === undefined ? {} : { options }),
      })
    },

    async reject(projectId: string, draftId: string): Promise<void> {
      await api.post(`${base(projectId)}/drafts/${id(draftId)}/reject`)
    },

    async redraft(projectId: string, draftId: string): Promise<void> {
      await api.post(`${base(projectId)}/drafts/${id(draftId)}/redraft`)
    },
  }
}
