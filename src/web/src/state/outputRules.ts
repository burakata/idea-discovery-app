// The rules of what Burak types for the idea page, apart from the screens and the stores so they
// can be tested and shared: the limits (the same as OutputContent.cs), the checks, the trimmed
// copy that is sent and compared, and the mapping to what the idea page shows.
import { LANGS } from '../languages'
import type { Bilingual, JobFlowStep, SimilarBusiness, Text } from '../projects/types'
import type {
  ConversationSummary,
  IdeaSnapshotContent,
  JobFlowContent,
  NextGuideContent,
  OutputContents,
  OutputKind,
  SavedOutput,
  SimilarBusinessesContent,
} from './context'
import type { DemoOutputs } from './types'

export const OUTPUT_LIMITS = {
  steps: 8,
  who: 80,
  what: 200,
  cards: 6,
  label: 60,
  how: 300,
  url: 300,
  snapshot: 600,
  topic: 120,
  questions: 3,
  question: 200,
}

export const STEP_ICONS: ReadonlyArray<JobFlowStep['icon']> = ['people', 'discussion', 'send', 'check']

// What can be wrong with a field. A key in the strings (consultant.ideaPage) for each.
export type OutputError =
  | 'tooManySteps'
  | 'tooManyCards'
  | 'whoMissing'
  | 'whoTooLong'
  | 'whatMissing'
  | 'whatTooLong'
  | 'labelMissing'
  | 'labelTooLong'
  | 'howMissing'
  | 'howTooLong'
  | 'badCharacter'
  | 'urlNotValid'
  | 'textMissing'
  | 'textTooLong'
  | 'topicMissing'
  | 'topicTooLong'
  | 'questionMissing'
  | 'questionTooLong'
  | 'tooManyQuestions'

// Errors by field: "steps", "step.<i>.who.<lang>", "card.<i>.url" and so on. Empty when the content can be sent.
export type OutputErrors = Record<string, OutputError>

// The API refuses control characters (and so line breaks) in these lines.
const hasControl = (text: string) => /[\u0000-\u001f\u007f-\u009f]/.test(text)

// A line of text: required, trimmed, limited, with no control character or line break.
function checkLine(
  value: string,
  max: number,
  missing: OutputError,
  tooLong: OutputError,
): OutputError | null {
  const text = value.trim()
  if (text === '') return missing
  if (text.length > max) return tooLong
  return hasControl(text) ? 'badCharacter' : null
}

// Absolute https only, as the API refuses anything else.
export function isHttpsUrl(value: string): boolean {
  if (value.length > OUTPUT_LIMITS.url || /\s/.test(value) || hasControl(value)) return false
  try {
    const url = new URL(value)
    return url.protocol === 'https:' && url.hostname !== ''
  } catch {
    return false
  }
}

const trimmed = (text: Bilingual): Bilingual =>
  Object.fromEntries(LANGS.map((lang) => [lang, (text[lang] ?? '').trim()])) as Bilingual

export function validateJobFlow(content: JobFlowContent): OutputErrors {
  const errors: OutputErrors = {}
  if (content.steps.length > OUTPUT_LIMITS.steps) errors.steps = 'tooManySteps'
  content.steps.forEach((step, index) => {
    for (const lang of LANGS) {
      const who = checkLine(step.who[lang] ?? '', OUTPUT_LIMITS.who, 'whoMissing', 'whoTooLong')
      if (who) errors[`step.${index}.who.${lang}`] = who
      const what = checkLine(step.what[lang] ?? '', OUTPUT_LIMITS.what, 'whatMissing', 'whatTooLong')
      if (what) errors[`step.${index}.what.${lang}`] = what
    }
  })
  return errors
}

export function validateSimilar(content: SimilarBusinessesContent): OutputErrors {
  const errors: OutputErrors = {}
  if (content.cards.length > OUTPUT_LIMITS.cards) errors.cards = 'tooManyCards'
  content.cards.forEach((card, index) => {
    for (const lang of LANGS) {
      const label = checkLine(card.label[lang] ?? '', OUTPUT_LIMITS.label, 'labelMissing', 'labelTooLong')
      if (label) errors[`card.${index}.label.${lang}`] = label
      const how = checkLine(card.how[lang] ?? '', OUTPUT_LIMITS.how, 'howMissing', 'howTooLong')
      if (how) errors[`card.${index}.how.${lang}`] = how
    }
    const url = (card.url ?? '').trim()
    if (url !== '' && !isHttpsUrl(url)) errors[`card.${index}.url`] = 'urlNotValid'
  })
  return errors
}

const blank = (text: Bilingual) => LANGS.every((lang) => (text[lang] ?? '').trim() === '')

export function validateSnapshot({ text }: IdeaSnapshotContent): OutputErrors {
  const errors: OutputErrors = {}
  if (blank(text)) return errors
  for (const lang of LANGS) {
    const error = checkLine(text[lang] ?? '', OUTPUT_LIMITS.snapshot, 'textMissing', 'textTooLong')
    if (error) errors[`text.${lang}`] = error
  }
  return errors
}

export function validateGuide({ topic, questions }: NextGuideContent): OutputErrors {
  const errors: OutputErrors = {}
  if (blank(topic) && questions.length === 0) return errors
  if (questions.length > OUTPUT_LIMITS.questions) errors.questions = 'tooManyQuestions'
  for (const lang of LANGS) {
    const error = checkLine(topic[lang] ?? '', OUTPUT_LIMITS.topic, 'topicMissing', 'topicTooLong')
    if (error) errors[`topic.${lang}`] = error
    questions.forEach((question, index) => {
      const error = checkLine(question[lang] ?? '', OUTPUT_LIMITS.question, 'questionMissing', 'questionTooLong')
      if (error) errors[`question.${index}.${lang}`] = error
    })
  }
  return errors
}

export const cleanSnapshot = ({ text }: IdeaSnapshotContent): IdeaSnapshotContent => ({ text: trimmed(text) })

export const cleanGuide = (content: NextGuideContent): NextGuideContent => ({
  conversationNumber: content.conversationNumber,
  topic: trimmed(content.topic),
  questions: content.questions.map(trimmed),
})

// The conversations a guide can be written for: the active one, and the one after the latest.
export function guideChoices(conversations: Pick<ConversationSummary, 'number' | 'state'>[]): { number: number; active: boolean }[] {
  const active = conversations.find((conversation) => conversation.state === 'active')
  const next = Math.max(0, ...conversations.map((conversation) => conversation.number)) + 1
  return [...(active ? [{ number: active.number, active: true }] : []), { number: next, active: false }]
}

// The paragraph the idea page shows, or nothing.
export const snapshotOf = (content: IdeaSnapshotContent | undefined): Bilingual | null =>
  content && !blank(content.text) ? content.text : null

// The topic of one conversation: of the latest guide saved for it, unless that one removed it.
export function topicOf(versions: Array<SavedOutput<'nextGuide'>>, number: number): Bilingual | null {
  const latest = versions.filter((version) => version.content.conversationNumber === number).at(-1)
  return latest && !blank(latest.content.topic) ? latest.content.topic : null
}

// The copy that is sent and compared: trimmed, an empty link left out, keys in a fixed order.
export function cleanJobFlow(content: JobFlowContent): JobFlowContent {
  return {
    steps: content.steps.map((step) => ({
      who: trimmed(step.who),
      what: trimmed(step.what),
      unknown: step.unknown,
      icon: step.icon,
    })),
  }
}

export function cleanSimilar(content: SimilarBusinessesContent): SimilarBusinessesContent {
  return {
    cards: content.cards.map((card) => {
      const url = (card.url ?? '').trim()
      return { label: trimmed(card.label), how: trimmed(card.how), ...(url ? { url } : {}) }
    }),
  }
}

const validators: { [K in OutputKind]: (content: OutputContents[K]) => OutputErrors } = {
  jobFlow: validateJobFlow,
  similarBusinesses: validateSimilar,
  ideaSnapshot: validateSnapshot,
  nextGuide: validateGuide,
}

const cleaners: { [K in OutputKind]: (content: OutputContents[K]) => OutputContents[K] } = {
  jobFlow: cleanJobFlow,
  similarBusinesses: cleanSimilar,
  ideaSnapshot: cleanSnapshot,
  nextGuide: cleanGuide,
}

export function validateOutput<K extends OutputKind>(kind: K, content: OutputContents[K]): OutputErrors {
  return validators[kind](content)
}

export function cleanOutput<K extends OutputKind>(kind: K, content: OutputContents[K]): OutputContents[K] {
  return cleaners[kind](content)
}

// Whether two cleaned contents are the same, so a save that changes nothing writes nothing.
export const sameContent = (a: unknown, b: unknown): boolean => JSON.stringify(a) === JSON.stringify(b)

// What the idea page shows. A step's id is its place in the list.
export function stepsOf(content: JobFlowContent): JobFlowStep[] {
  return content.steps.map((step, index) => ({ id: `step-${index}`, ...step }))
}

export function businessesOf(content: SimilarBusinessesContent): SimilarBusiness[] {
  return content.cards.map((card) => ({ name: card.label, how: card.how, ...(card.url ? { url: card.url } : {}) }))
}

// The other way, for the demo's seed: the sample's config as a first version. A text missing in a
// language stays empty, so the checks above refuse it.
const both = (text: Text): Bilingual =>
  Object.fromEntries(LANGS.map((lang) => [lang, text[lang] ?? ''])) as Bilingual

export function jobFlowFrom(steps: JobFlowStep[]): JobFlowContent {
  return {
    steps: steps.map(({ who, what, unknown, icon }) => ({ who: both(who), what: both(what), unknown, icon })),
  }
}

export function similarFrom(businesses: SimilarBusiness[]): SimilarBusinessesContent {
  return {
    cards: businesses.map((business) => ({
      label: business.name,
      how: business.how,
      ...(business.url ? { url: business.url } : {}),
    })),
  }
}

// The demo's saved versions, oldest first (the API keeps the same in its table).
export const emptyOutputs = (): DemoOutputs => ({
  jobFlow: [],
  similarBusinesses: [],
  ideaSnapshot: [],
  nextGuide: [],
})

// The latest version of a kind, or null. With `conversation`, the latest next guide of that one.
export function latestOf<K extends OutputKind>(
  outputs: DemoOutputs,
  kind: K,
  conversation?: number,
): SavedOutput<K> | null {
  const versions = outputs[kind] as Array<SavedOutput<K>>
  const wanted =
    conversation === undefined
      ? versions
      : versions.filter((version) => (version.content as NextGuideContent).conversationNumber === conversation)
  return wanted[wanted.length - 1] ?? null
}

// A list with one item moved a place up (-1) or down (1); the same list when it cannot move.
export function moved<T>(list: readonly T[], index: number, by: -1 | 1): T[] {
  const to = index + by
  if (to < 0 || to >= list.length) return [...list]
  const next = [...list]
  ;[next[index], next[to]] = [next[to], next[index]]
  return next
}

// Content with nothing in it: saving it removes the output, so a draft like that is never approved.
export function blankOutput(content: OutputContents[OutputKind]): boolean {
  if ('steps' in content) return content.steps.length === 0
  if ('cards' in content) return content.cards.length === 0
  return snapshotOf({ text: 'text' in content ? content.text : content.topic }) === null
}

// What a content says, a line at a time in every language, for showing it as plain text.
export function outputLines(content: OutputContents[OutputKind]): Bilingual[] {
  if ('text' in content) return [content.text]
  if ('topic' in content) return [content.topic, ...content.questions]
  const pairs: [Bilingual, Bilingual][] =
    'steps' in content ? content.steps.map((s) => [s.who, s.what]) : content.cards.map((c) => [c.label, c.how])
  return pairs.map(
    ([name, said]) => Object.fromEntries(LANGS.map((lang) => [lang, `${name[lang]}: ${said[lang]}`])) as Bilingual,
  )
}
