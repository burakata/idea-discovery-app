import { describe, expect, it } from 'vitest'
import en from './en'
import tr from './tr'

describe('the privacy notice', () => {
  it('has the same sections, paragraphs and points in both languages', () => {
    expect(en.privacy.sections.length).toBeGreaterThan(0)
    expect(tr.privacy.sections.map((s) => [s.paragraphs.length, s.points.length])).toEqual(
      en.privacy.sections.map((s) => [s.paragraphs.length, s.points.length]),
    )
  })

  it('has no empty text in either language', () => {
    for (const strings of [en, tr]) {
      const { sections, ...single } = strings.privacy
      const texts = [
        ...Object.values(single),
        ...sections.flatMap((s) => [s.title, ...s.paragraphs, ...s.points]),
      ]
      expect(texts.length).toBeGreaterThan(10)
      for (const text of texts) expect(text.trim()).not.toBe('')
    }
  })

  it('names the responsible person through the placeholder, in both languages', () => {
    for (const strings of [en, tr]) expect(strings.privacy.responsible).toContain('{name}')
  })

  it('states the same periods in both languages', () => {
    const numbers = (text: string) => text.match(/\d+/g) ?? []
    const all = (s: typeof en) => s.privacy.sections.flatMap((x) => [...x.paragraphs, ...x.points]).map(numbers)
    expect(all(tr)).toEqual(all(en))
  })
})
