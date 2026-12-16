// What the shared summary screen decides, as plain functions so the rules can be tested
// without React: who may act on a statement, what the add and edit form holds and when it can
// be sent, which owners can be named, and what the card says about a statement's source.
import { ApiError, type ErrorKey } from '../api/client'
import { LANGS, LANG_LABELS, type Lang } from '../languages'
import { MAX_IDLE_TRANSLATION_READS, POLL_INTERVAL_MS, TRANSLATION_READ_EVERY } from '../state/conversationFeed'
import type { Bilingual } from '../projects/types'
import type {
  ProposalEdit,
  RoomMember,
  SummaryInput,
  SummaryPerson,
  SummarySource,
  SummaryProposal,
  SummaryStatement,
} from '../state/context'
import { fill } from '../strings'
import type { Strings } from '../strings/en'

export const SOURCES: readonly SummarySource[] = ['discussion', 'inPerson', 'onPaper']

// Read promptly for the first correction, then at most as often as a finished discussion.
export function correctionReadDelay(statements: SummaryStatement[], lang: Lang, attempt: number, now = Date.now()) {
  if (attempt >= MAX_IDLE_TRANSLATION_READS) return null
  // A new correction starts with the writer's interface language. Give the worker two
  // minutes to identify a different language even if the initial label matches the reader.
  const recent = now - 2 * 60_000
  const waiting = statements.some((statement) => statement.reactions.some(({ correction, updatedAt }) =>
    correction && !correction.translation && (correction.language !== lang || (updatedAt && Date.parse(updatedAt) > recent)),
  ))
  return waiting ? POLL_INTERVAL_MS * Math.min(2 ** attempt, TRANSLATION_READ_EVERY) : null
}

// Owners answer an early interpretation, and only owners do. Burak never answers.
export const ownerCanReact = (statement: SummaryStatement, isConsultant: boolean) =>
  !isConsultant && statement.group === 'early'

// Keep earlier answers on the card, but only the current wording can have a pressed button.
export const currentReactionOf = (statement: SummaryStatement, personId: string | undefined) =>
  statement.reactions.find((reaction) => reaction.person.id === personId && reaction.earlierText === null)

// A response to older wording is history. The owner still needs to check the current text.
export function pendingChecks(statements: SummaryStatement[], ownerId: string) {
  return statements.filter((row) => ownerCanReact(row, false) && !currentReactionOf(row, ownerId))
}

// Keep a stable reading order while someone reacts or edits a correction.
export function reviewOrder(rows: SummaryStatement[], pendingOnEntry: ReadonlySet<string>) {
  return [...rows].sort((a, b) => Number(pendingOnEntry.has(b.id)) - Number(pendingOnEntry.has(a.id)))
}

// An owner's refusal as the text key to show. A statement that is gone (404) reads as changed:
// the page is read again and shows what is there now.
export function ownerErrorKey(failure: unknown): ErrorKey {
  if (failure instanceof ApiError) return failure.status === 404 ? 'summaryChanged' : failure.key
  return 'generic'
}

// "Source: the discussion" or, for a statement of a numbered conversation, "Source: conversation 2".
export function sourceLine(statement: SummaryStatement, t: Strings): string {
  const s = t.summary
  if (statement.source === 'inPerson') return s.sourceInPerson
  if (statement.source === 'onPaper') return s.sourceOnPaper
  return statement.conversationNumber === null
    ? s.sourceDiscussion
    : fill(s.sourceConversation, { number: String(statement.conversationNumber) })
}

export function metaLine(statement: SummaryStatement, t: Strings): string {
  const parts = [sourceLine(statement, t)]
  if (statement.saidBy.length > 0) {
    parts.push(fill(t.summary.saidBy, { names: statement.saidBy.map((person) => person.name).join(', ') }))
  }
  return parts.join(' · ')
}

// The owners Burak can name on a statement: this project's owners now, and anyone already named
// who has since left (shown, so he can see them and take them off).
export function namable(members: RoomMember[], named: SummaryPerson[]): SummaryPerson[] {
  const owners = members
    .filter((member) => member.role === 'owner')
    .map((member) => ({ id: member.userId, name: member.displayName, left: false }))
  const gone = named.filter((person) => !owners.some((owner) => owner.id === person.id))
  return [...owners, ...gone.map((person) => ({ ...person, left: true }))]
}

export interface StatementForm {
  text: Bilingual
  group: 'early' | 'open'
  source: SummarySource
  saidBy: string[]
}

const emptyText = () => Object.fromEntries(LANGS.map((lang) => [lang, ''])) as Bilingual

export const newForm = (group: 'early' | 'open'): StatementForm => ({
  text: emptyText(),
  group,
  source: 'discussion',
  saidBy: [],
})

export const formOf = (statement: SummaryStatement): StatementForm => ({
  text: { ...statement.text },
  group: statement.group === 'open' ? 'open' : 'early',
  source: statement.source,
  saidBy: statement.saidBy.map((person) => person.id),
})

// Every language is written (the boxes stop at the limit themselves).
export function formProblem(form: StatementForm): 'missing' | null {
  const texts = LANGS.map((lang) => form.text[lang].trim())
  if (texts.some((text) => text === '')) return 'missing'
  return null
}

// On an edit of a Confirmed statement the group is left out: it stays Confirmed.
export function toInput(form: StatementForm, confirmed = false): SummaryInput {
  return {
    text: Object.fromEntries(LANGS.map((lang) => [lang, form.text[lang].trim()])) as Bilingual,
    ...(confirmed ? {} : { group: form.group }),
    source: form.source,
    saidBy: form.saidBy,
  }
}

// One box per language, labelled with the language's own name, in the order of languages.ts.
export const textFields = (): { lang: Lang; label: string }[] =>
  LANGS.map((lang) => ({ lang, label: LANG_LABELS[lang].full }))

export const formatDate = (iso: string, lang: Lang) =>
  new Intl.DateTimeFormat(LANG_LABELS[lang].locale, { day: 'numeric', month: 'long', year: 'numeric' }).format(
    new Date(iso),
  )

// The demo's export: a plain text file of the summary in the reader's language.
export function exportText(
  statements: SummaryStatement[],
  lang: Lang,
  t: Strings,
  heading: string,
): string {
  const groups = [
    { key: 'confirmed', title: t.summary.confirmed, help: t.summary.confirmedHelp },
    { key: 'early', title: t.summary.early, help: t.summary.earlyHelp },
    { key: 'open', title: t.summary.open, help: t.summary.openHelp },
  ] as const
  const lines = [heading, t.summary.title, '']
  for (const group of groups) {
    lines.push(group.title.toLocaleUpperCase(lang), group.help)
    const inGroup = statements.filter((statement) => statement.group === group.key)
    if (inGroup.length === 0) lines.push(`  ${t.summary.empty}`)
    for (const statement of inGroup) {
      lines.push(`- ${statement.text[lang]}`)
      for (const reaction of statement.reactions) {
        const label = reaction.kind === 'right' ? t.summary.right : t.summary.notRight
        const correction = reaction.correction ? ` — ${reaction.correction.text}` : ''
        lines.push(`    ${reaction.person.name}: ${label}${correction}`)
      }
    }
    lines.push('')
  }
  return lines.join('\n')
}

// What Burak changed, left out where he changed nothing: the suggestion goes as the Lead wrote it.
export function proposalEdit(proposal: SummaryProposal, text: Bilingual, group: 'early' | 'open'): ProposalEdit | undefined {
  const textChanged = LANGS.some((lang) => text[lang].trim() !== proposal.text[lang])
  const groupChanged = group !== proposal.group
  if (!textChanged && !groupChanged) return undefined
  return {
    ...(textChanged ? { text: Object.fromEntries(LANGS.map((lang) => [lang, text[lang].trim()])) as Bilingual } : {}),
    ...(groupChanged ? { group } : {}),
  }
}
