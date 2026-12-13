// The shared summary from the API, checked where it comes in (docs/engineering.md section 7).
// A statement with no id, an unknown group or source, or text missing in a language is left out:
// it is never shown as something it is not. The routes are in SummaryEndpoints.cs.
import { DEFAULT_LANG, isLang, LANGS } from '../languages'
import type { Bilingual } from '../projects/types'
import type {
  SourceMessage,
  SummaryGroup,
  SummaryInput,
  SummaryKind,
  SummaryPerson,
  SummaryReaction,
  SummarySource,
  SummaryStatement,
} from '../state/context'
import { ApiError, type ApiClient } from './client'

// The API's limit on each text (SummaryEndpoints.MaxTextLength): of a statement and of a correction.
export const MAX_SUMMARY_TEXT = 1000

type Row = Record<string, unknown>

const groups: readonly SummaryGroup[] = ['confirmed', 'early', 'open']
const sources: readonly SummarySource[] = ['discussion', 'inPerson', 'onPaper']
const kinds: readonly SummaryKind[] = ['right', 'notRight']

// Text in every language of the app, or null when any is missing or empty.
export function toBilingual(value: unknown): Bilingual | null {
  if (!value || typeof value !== 'object') return null
  const row = value as Row
  const text = {} as Bilingual
  for (const lang of LANGS) {
    const one = row[lang]
    if (typeof one !== 'string' || one.trim() === '') return null
    text[lang] = one
  }
  return text
}

function toPerson(value: unknown): SummaryPerson | null {
  if (!value || typeof value !== 'object') return null
  const p = value as Row
  if (typeof p.id !== 'string' || p.id === '') return null
  return { id: p.id, name: typeof p.name === 'string' ? p.name : '', left: p.left === true }
}

function toReaction(value: unknown): SummaryReaction | null {
  if (!value || typeof value !== 'object') return null
  const r = value as Row
  if (typeof r.personId !== 'string' || r.personId === '') return null
  if (!kinds.includes(r.kind as SummaryKind)) return null
  const correction = r.correction as Row | null | undefined
  return {
    person: { id: r.personId, name: typeof r.name === 'string' ? r.name : '', left: r.left === true },
    kind: r.kind as SummaryKind,
    ...(typeof r.updatedAt === 'string' ? { updatedAt: r.updatedAt } : {}),
    correction:
      correction && typeof correction.text === 'string' && correction.text !== ''
        ? {
            text: correction.text,
            language: isLang(correction.language) ? correction.language : DEFAULT_LANG,
            ...(typeof correction.translation === 'string' && correction.translation !== ''
              ? { translation: correction.translation }
              : {}),
          }
        : null,
    earlierText: toBilingual(r.earlierText),
  }
}

const roles: readonly SourceMessage['authorRole'][] = ['owner', 'consultant', 'former participant']

// A source message with no id or text is left out: a statement never claims a message it cannot show.
export function toSource(value: unknown): SourceMessage | null {
  if (!value || typeof value !== 'object') return null
  const m = value as Row
  if (typeof m.messageId !== 'string' || m.messageId === '') return null
  if (typeof m.text !== 'string' || m.text === '') return null
  return {
    messageId: m.messageId,
    conversationNumber: typeof m.conversationNumber === 'number' ? m.conversationNumber : 0,
    number: typeof m.number === 'number' ? m.number : 0,
    authorName: typeof m.authorName === 'string' ? m.authorName : '',
    authorRole: roles.includes(m.authorRole as SourceMessage['authorRole'])
      ? (m.authorRole as SourceMessage['authorRole'])
      : 'former participant',
    authorLeft: m.authorLeft === true,
    text: m.text,
    language: isLang(m.language) ? m.language : DEFAULT_LANG,
    createdAt: typeof m.createdAt === 'string' ? m.createdAt : '',
    translation: typeof m.translation === 'string' && m.translation !== '' ? m.translation : null,
  }
}

export const toSources = (rows: unknown): SourceMessage[] =>
  Array.isArray(rows) ? rows.map(toSource).filter((source): source is SourceMessage => source !== null) : []

export function toStatement(value: unknown): SummaryStatement | null {
  if (!value || typeof value !== 'object') return null
  const s = value as Row
  if (typeof s.id !== 'string' || s.id === '') return null
  if (typeof s.version !== 'number' || !Number.isSafeInteger(s.version) || s.version < 1) return null
  if (!groups.includes(s.group as SummaryGroup) || !sources.includes(s.source as SummarySource)) return null
  const text = toBilingual(s.text)
  if (!text) return null
  const list = <T>(rows: unknown, map: (row: unknown) => T | null): T[] =>
    Array.isArray(rows) ? rows.map(map).filter((item): item is T => item !== null) : []
  return {
    id: s.id,
    group: s.group as SummaryGroup,
    text,
    source: s.source as SummarySource,
    conversationNumber: typeof s.conversationNumber === 'number' ? s.conversationNumber : null,
    saidBy: list(s.saidBy, toPerson),
    version: s.version,
    confirmedByName: typeof s.confirmedByName === 'string' ? s.confirmedByName : null,
    confirmedAt: typeof s.confirmedAt === 'string' ? s.confirmedAt : null,
    reactions: list(s.reactions, toReaction),
    // Only Burak's read has the field; an owner's never does.
    ...(Array.isArray(s.sources) ? { sources: toSources(s.sources) } : {}),
  }
}

// An answer that is not a statement is a broken server, not something to show.
function oneStatement(body: unknown): SummaryStatement {
  const statement = toStatement(body)
  if (!statement) throw new ApiError(502, null)
  return statement
}

export function toStatements(body: unknown): SummaryStatement[] {
  const rows = (body as Row | null)?.statements
  if (!Array.isArray(rows)) throw new ApiError(502, null)
  return rows.map(toStatement).filter((statement): statement is SummaryStatement => statement !== null)
}

// The request body for an add or an edit; what was left out is left out of the request.
export function toStatementBody(input: SummaryInput) {
  return {
    text: input.text,
    ...(input.group ? { group: input.group } : {}),
    source: input.source,
    ...(input.saidBy ? { saidBy: input.saidBy } : {}),
  }
}

export function createSummaryApi(api: ApiClient) {
  const id = encodeURIComponent
  // A 404 on one statement says that statement is gone, not the project: the person stays.
  const one = { expectMissing: true }
  const owner = (projectId: string, statementId: string) => `/projects/${id(projectId)}/summary/${id(statementId)}`
  const burak = (projectId: string, statementId: string) =>
    `/consultant/projects/${id(projectId)}/summary/${id(statementId)}`
  return {
    async list(projectId: string): Promise<SummaryStatement[]> {
      return toStatements(await api.get<unknown>(`/projects/${id(projectId)}/summary`))
    },

    async react(projectId: string, statementId: string, version: number, kind: SummaryKind, correction?: string) {
      const body = { version, kind, correction }
      return oneStatement(await api.post<unknown>(`${owner(projectId, statementId)}/reaction`, body, one))
    },

    async clearReaction(projectId: string, statementId: string, version: number) {
      return oneStatement(await api.post<unknown>(`${owner(projectId, statementId)}/reaction/remove`, { version }, one))
    },

    async add(projectId: string, input: SummaryInput) {
      return oneStatement(await api.post<unknown>(`/consultant/projects/${id(projectId)}/summary`, toStatementBody(input)))
    },

    async confirm(projectId: string, statementId: string) {
      return oneStatement(await api.post<unknown>(`${burak(projectId, statementId)}/confirm`, undefined, one))
    },

    async edit(projectId: string, statementId: string, input: SummaryInput) {
      return oneStatement(await api.post<unknown>(`${burak(projectId, statementId)}/edit`, toStatementBody(input), one))
    },

    async remove(projectId: string, statementId: string): Promise<void> {
      await api.post(`${burak(projectId, statementId)}/remove`, undefined, one)
    },
  }
}
