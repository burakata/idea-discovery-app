// Short multiple-choice questions (PRD R16, A13), as plain code so both builds share the rules.
// An answer is the person's own message linked to an option; it never decides anything.
import { LANGS, type Lang } from '../languages'
import type { Bilingual } from '../projects/types'
import type { MessageQuestion, QuestionOption, RoomMessage } from './context'
import type { AnswerChoice } from './unsentText'

export const MIN_OPTIONS = 2
export const MAX_OPTIONS = 5
export const MAX_OPTION_LENGTH = 80

export interface AppOptionLabels {
  somethingElse: string
  notDecided: string
}

// A saved choice carries no label. Only the matching question in the current thread supplies it.
export function selectedOption(messages: Pick<RoomMessage, 'id' | 'question'>[], choice: AnswerChoice) {
  const question = messages.find((message) => message.id === choice.messageId)?.question
  return question?.options.find((option) => option.id === choice.optionId)
}

// What an option reads as: the given ones in the reader's language, the app's two from the strings.
export function optionLabel(option: QuestionOption, lang: Lang, labels: AppOptionLabels): string {
  if (option.kind === 'somethingElse') return labels.somethingElse
  if (option.kind === 'notDecided') return labels.notDecided
  return option.text?.[lang] ?? ''
}

// The message an answer posts: the option's label in the writer's language, then their note.
export function answerText(label: string, note: string): string {
  const extra = note.trim()
  return extra ? `${label}\n${extra}` : label
}

// A question as stored: the given options in order, then "Something else" and "Not decided".
export function buildQuestionOptions(messageId: string, given: Bilingual[]): QuestionOption[] {
  return [
    ...given.map((text, index) => ({ id: `${messageId}-o${index + 1}`, kind: 'given' as const, text })),
    { id: `${messageId}-else`, kind: 'somethingElse', text: null },
    { id: `${messageId}-undecided`, kind: 'notDecided', text: null },
  ]
}

export function givenOptions(question: MessageQuestion | undefined): Bilingual[] {
  return (question?.options ?? []).flatMap((option) => (option.kind === 'given' && option.text ? [option.text] : []))
}

// A list of options with every language filled in, trimmed; null when it is not 2 to 5 of those.
export function cleanOptions(options: unknown): Bilingual[] | null {
  if (!Array.isArray(options) || options.length < MIN_OPTIONS || options.length > MAX_OPTIONS) return null
  const result: Bilingual[] = []
  for (const option of options) {
    if (!option || typeof option !== 'object') return null
    const clean = {} as Bilingual
    for (const lang of LANGS) {
      const value = (option as Record<string, unknown>)[lang]
      const text = typeof value === 'string' ? value.trim() : ''
      if (!text || text.length > MAX_OPTION_LENGTH) return null
      clean[lang] = text
    }
    result.push(clean)
  }
  return result
}
