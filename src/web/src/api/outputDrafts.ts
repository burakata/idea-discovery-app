// The calls for the AI's drafts of outputs, all Burak's: ask for a draft, read the drafts that wait, approve one
// as he edited it, or reject it. What comes back is checked where it comes in; a draft that cannot
// be read is left out. The routes are in OutputDraftEndpoints.cs and SpecialistEndpoints.cs.
import type { AgentSource, DraftableKind, DraftContent, OutputDraft } from '../state/context'
import { draftRoles } from '../state/specialistRules'
import { toDraftableKind, toDraftBasis, toSource } from './agentRuns'
import { ApiError, type ApiClient } from './client'
import { outputReaders, outputSlugs } from './outputs'

type Row = Record<string, unknown>

const isRow = (value: unknown): value is Row => !!value && typeof value === 'object' && !Array.isArray(value)

export function toOutputDraft(value: unknown): OutputDraft | null {
  if (!isRow(value) || typeof value.id !== 'string' || value.id === '') return null
  const output = toDraftableKind(value.output)
  const basis = toDraftBasis(value)
  const content = output ? outputReaders[output](value.content) : null
  if (!output || !basis || !content) return null
  return {
    id: value.id,
    output,
    conversationNumber: typeof value.conversationNumber === 'number' ? value.conversationNumber : null,
    content,
    ...basis,
    sources: Array.isArray(value.sources)
      ? value.sources.map(toSource).filter((source): source is AgentSource => source !== null)
      : [],
    newMessages: value.newMessages === true,
    newerVersion: value.newerVersion === true,
    createdAt: typeof value.createdAt === 'string' ? value.createdAt : '',
  }
}

export function createOutputDraftApi(api: ApiClient) {
  const id = encodeURIComponent
  const base = (projectId: string) => `/consultant/projects/${id(projectId)}`
  return {
    async list(projectId: string): Promise<OutputDraft[]> {
      const body = await api.get<unknown>(`${base(projectId)}/output-drafts`)
      if (!isRow(body) || !Array.isArray(body.drafts)) throw new ApiError(502, null)
      return body.drafts.map(toOutputDraft).filter((draft): draft is OutputDraft => draft !== null)
    },

    // The 202 answer is not read: the run list shows it.
    async ask(projectId: string, output: DraftableKind, conversation?: number, focus?: string): Promise<void> {
      await api.post(`${base(projectId)}/agent-runs`, {
        role: draftRoles[output],
        output: outputSlugs[output],
        ...(focus ? { focus } : {}),
        ...(conversation === undefined ? {} : { conversation }),
      })
    },

    // A 404 on a draft says the draft is gone, not the project: Burak stays.
    async approve(projectId: string, draftId: string, content: DraftContent): Promise<void> {
      await api.post(`${base(projectId)}/output-drafts/${id(draftId)}/approve`, content, { expectMissing: true })
    },

    async reject(projectId: string, draftId: string): Promise<void> {
      await api.post(`${base(projectId)}/output-drafts/${id(draftId)}/reject`, undefined, { expectMissing: true })
    },
  }
}
