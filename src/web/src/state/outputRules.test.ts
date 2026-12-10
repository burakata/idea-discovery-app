import { describe, expect, it } from 'vitest'
import { LANGS } from '../languages'
import type { JobFlowContent, SimilarBusinessesContent } from './context'
import {
  cleanSimilar,
  moved,
  OUTPUT_LIMITS,
  sameContent,
  validateJobFlow,
  validateSimilar,
} from './outputRules'

const text = (value: string) => Object.fromEntries(LANGS.map((lang) => [lang, value])) as Record<(typeof LANGS)[number], string>
const step = (who = 'Cook', what = 'Cooks'): JobFlowContent['steps'][number] => ({
  who: text(who),
  what: text(what),
  unknown: false,
  icon: 'people',
})
const card = (over: Partial<SimilarBusinessesContent['cards'][number]> = {}) => ({
  label: text('Box'),
  how: text('Sells boxes'),
  ...over,
})

describe('the job flow rules', () => {
  it('accepts no steps, and steps right at the limits', () => {
    expect(validateJobFlow({ steps: [] })).toEqual({})
    const full = Array.from({ length: OUTPUT_LIMITS.steps }, () =>
      step('w'.repeat(OUTPUT_LIMITS.who), 'x'.repeat(OUTPUT_LIMITS.what)),
    )
    expect(validateJobFlow({ steps: full })).toEqual({})
  })

  it('refuses a ninth step, an over-long field and a missing or blank language', () => {
    expect(validateJobFlow({ steps: Array.from({ length: 9 }, () => step()) }).steps).toBe('tooManySteps')
    const errors = validateJobFlow({
      steps: [
        step('w'.repeat(OUTPUT_LIMITS.who + 1), 'x'.repeat(OUTPUT_LIMITS.what + 1)),
        { ...step(), what: { ...text('ok'), [LANGS[1]]: '   ' } },
      ],
    })
    expect(errors[`step.0.who.${LANGS[0]}`]).toBe('whoTooLong')
    expect(errors[`step.0.what.${LANGS[1]}`]).toBe('whatTooLong')
    expect(errors[`step.1.what.${LANGS[1]}`]).toBe('whatMissing')
    expect(errors[`step.1.what.${LANGS[0]}`]).toBeUndefined()
  })

  it('refuses a line break and other control characters', () => {
    expect(validateJobFlow({ steps: [step('Two\nlines')] })[`step.0.who.${LANGS[0]}`]).toBe('badCharacter')
    expect(validateJobFlow({ steps: [step('Bell\u0007')] })[`step.0.who.${LANGS[0]}`]).toBe('badCharacter')
  })
})

describe('the similar businesses rules', () => {
  it('accepts no cards, the limits and a missing link', () => {
    expect(validateSimilar({ cards: [] })).toEqual({})
    const full = Array.from({ length: OUTPUT_LIMITS.cards }, () =>
      card({ label: text('l'.repeat(OUTPUT_LIMITS.label)), how: text('h'.repeat(OUTPUT_LIMITS.how)), url: '  ' }),
    )
    expect(validateSimilar({ cards: full })).toEqual({})
  })

  it('refuses a seventh card, over-long fields and a missing language', () => {
    expect(validateSimilar({ cards: Array.from({ length: 7 }, () => card()) }).cards).toBe('tooManyCards')
    const errors = validateSimilar({
      cards: [card({ label: text('l'.repeat(61)), how: { ...text('x'), [LANGS[0]]: '' } })],
    })
    expect(errors[`card.0.label.${LANGS[0]}`]).toBe('labelTooLong')
    expect(errors[`card.0.how.${LANGS[0]}`]).toBe('howMissing')
  })

  it('takes https links only', () => {
    const urlError = (url: string) => validateSimilar({ cards: [card({ url })] })['card.0.url']
    expect(urlError('https://example.com/a?b=1')).toBeUndefined()
    expect(urlError('http://example.com')).toBe('urlNotValid')
    expect(urlError('javascript:alert(1)')).toBe('urlNotValid')
    expect(urlError('//example.com')).toBe('urlNotValid')
    expect(urlError('https://exa mple.com')).toBe('urlNotValid')
    expect(urlError('https://example.com/' + 'a'.repeat(300))).toBe('urlNotValid')
  })
})

describe('comparing and moving', () => {
  it('sees a trimmed copy as the same content and an empty link as none', () => {
    const a = cleanSimilar({ cards: [card({ label: text(' Box '), url: ' ' })] })
    const b = cleanSimilar({ cards: [card()] })
    expect(sameContent(a, b)).toBe(true)
    expect(sameContent(a, cleanSimilar({ cards: [card({ how: text('Other') })] }))).toBe(false)
  })

  it('moves an item one place and stays put at the ends', () => {
    expect(moved(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c'])
    expect(moved(['a', 'b', 'c'], 1, 1)).toEqual(['a', 'c', 'b'])
    expect(moved(['a', 'b', 'c'], 0, -1)).toEqual(['a', 'b', 'c'])
    expect(moved(['a', 'b', 'c'], 2, 1)).toEqual(['a', 'b', 'c'])
  })
})
