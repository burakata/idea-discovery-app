// Burak's calls for the idea page's job flow and similar businesses: read the latest saved
// version, save a new one. The routes are in OutputEndpoints.cs.
import type { OutputContents, OutputKind, SavedOutput } from '../state/context'
import { ApiError, type ApiClient } from './client'
import { toGuideContent, toJobFlowContent, toSimilarContent, toSnapshotContent } from './idea'

// The API's name for each kind in its routes.
export const outputSlugs: Record<OutputKind, string> = {
  jobFlow: 'job-flow',
  similarBusinesses: 'similar-businesses',
  ideaSnapshot: 'idea-snapshot',
  nextGuide: 'next-guide',
}

export const outputReaders: { [K in OutputKind]: (value: unknown) => OutputContents[K] | null } = {
  jobFlow: toJobFlowContent,
  similarBusinesses: toSimilarContent,
  ideaSnapshot: toSnapshotContent,
  nextGuide: toGuideContent,
}

// The latest version, or null when nothing was saved or the answer cannot be read.
export function toSavedOutput<K extends OutputKind>(kind: K, body: unknown): SavedOutput<K> | null {
  const current = ((body ?? {}) as Record<string, unknown>).current as Record<string, unknown> | null | undefined
  if (!current || typeof current.number !== 'number') return null
  const content = outputReaders[kind](current.content)
  if (!content) return null
  return {
    number: current.number,
    content,
    createdAt: typeof current.createdAt === 'string' ? current.createdAt : '',
  }
}

export function createOutputApi(api: ApiClient) {
  const route = (projectId: string, kind: OutputKind) =>
    `/consultant/projects/${encodeURIComponent(projectId)}/outputs/${outputSlugs[kind]}`
  return {
    async get<K extends OutputKind>(
      projectId: string,
      kind: K,
      conversation?: number,
    ): Promise<SavedOutput<K> | null> {
      const query = conversation === undefined ? '' : `?conversation=${conversation}`
      return toSavedOutput(kind, await api.get<unknown>(route(projectId, kind) + query))
    },

    // The answer is the latest version: the new one, or the current one when nothing changed.
    async save<K extends OutputKind>(
      projectId: string,
      kind: K,
      content: OutputContents[K],
    ): Promise<SavedOutput<K>> {
      const saved = toSavedOutput(kind, await api.put<unknown>(route(projectId, kind), content))
      if (!saved) throw new ApiError(502, null)
      return saved
    },
  }
}
