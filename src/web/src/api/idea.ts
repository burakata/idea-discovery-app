// What the idea page shows, from GET /projects/{id}/idea, checked where it comes in
// (docs/engineering.md section 7). A step or card missing a language, or a step with an icon
// this client does not know, is left out: it is never shown as something it is not. A link that
// is not https is dropped from its card. The routes are in OutputEndpoints.cs.
import { LANGS } from '../languages'
import { emptyBilingual, type Bilingual, type JobFlowStep, type SimilarBusiness } from '../projects/types'
import type {
  IdeaSnapshotContent,
  JobFlowContent,
  NextGuideContent,
  SimilarBusinessesContent,
} from '../state/context'
import { businessesOf, isHttpsUrl, STEP_ICONS, stepsOf } from '../state/outputRules'
import type { ApiClient } from './client'
import { toBilingual } from './summary'

type Row = Record<string, unknown>

const rows = (value: unknown): Row[] => (Array.isArray(value) ? (value as Row[]).filter((row) => row && typeof row === 'object') : [])

// The steps of a job flow, or null when there is no flow (nothing saved, or not an object).
export function toJobFlowContent(value: unknown): JobFlowContent | null {
  if (!value || typeof value !== 'object') return null
  const steps: JobFlowContent['steps'] = []
  for (const row of rows((value as Row).steps)) {
    const who = toBilingual(row.who)
    const what = toBilingual(row.what)
    const icon = STEP_ICONS.find((known) => known === row.icon)
    if (!who || !what || !icon) continue
    steps.push({ who, what, unknown: row.unknown === true, icon })
  }
  return { steps }
}

export function toSimilarContent(value: unknown): SimilarBusinessesContent | null {
  if (!value || typeof value !== 'object') return null
  const cards: SimilarBusinessesContent['cards'] = []
  for (const row of rows((value as Row).cards)) {
    const label = toBilingual(row.label)
    const how = toBilingual(row.how)
    if (!label || !how) continue
    cards.push({ label, how, ...(typeof row.url === 'string' && isHttpsUrl(row.url) ? { url: row.url } : {}) })
  }
  return { cards }
}

// A text of a saved output that may have been removed: in every language, or empty in every one.
function toRemovable(value: unknown): Bilingual | null {
  const text = toBilingual(value)
  if (text) return text
  const row = (value && typeof value === 'object' ? value : null) as Row | null
  return row && LANGS.every((lang) => row[lang] === '') ? emptyBilingual() : null
}

export function toSnapshotContent(value: unknown): IdeaSnapshotContent | null {
  const text = toRemovable((value as Row | null | undefined)?.text)
  return text ? { text } : null
}

export function toGuideContent(value: unknown): NextGuideContent | null {
  const row = (value && typeof value === 'object' ? value : {}) as Row
  const topic = toRemovable(row.topic)
  if (!topic || typeof row.conversationNumber !== 'number' || !Array.isArray(row.questions)) return null
  const questions = row.questions.map(toBilingual).filter((question): question is Bilingual => question !== null)
  return { conversationNumber: row.conversationNumber, topic, questions }
}

export interface Idea {
  jobFlow: JobFlowStep[]
  similarBusinesses: SimilarBusiness[]
  // Left out when there is no snapshot.
  snapshot?: Bilingual
}

export function toIdea(body: unknown): Idea {
  const row = (body && typeof body === 'object' ? body : {}) as Row
  const flow = toJobFlowContent(row.jobFlow)
  const similar = toSimilarContent(row.similarBusinesses)
  const snapshot = toBilingual((row.snapshot as Row | null | undefined)?.text)
  return {
    jobFlow: flow ? stepsOf(flow) : [],
    similarBusinesses: similar ? businessesOf(similar) : [],
    ...(snapshot ? { snapshot } : {}),
  }
}

export function createIdeaApi(api: ApiClient) {
  return {
    async read(projectId: string): Promise<Idea> {
      return toIdea(await api.get<unknown>(`/projects/${encodeURIComponent(projectId)}/idea`))
    },
  }
}
