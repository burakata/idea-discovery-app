import { describe, expect, it } from 'vitest'
import { toIdea } from './idea'
import { toSavedOutput } from './outputs'

const both = (en: string, tr = en + ' (tr)') => ({ en, tr })
const step = (over: Record<string, unknown> = {}) => ({
  who: both('Cook'),
  what: both('Cooks'),
  unknown: false,
  icon: 'people',
  ...over,
})
const card = (over: Record<string, unknown> = {}) => ({ label: both('Box'), how: both('Sells boxes'), ...over })

describe('the idea page from the API', () => {
  it('maps steps (ids from the place in the list) and cards (the label is the name)', () => {
    const idea = toIdea({
      jobFlow: { steps: [step(), step({ unknown: true, icon: 'check' })] },
      similarBusinesses: { cards: [card({ url: 'https://example.com/a' })] },
    })
    expect(idea.jobFlow.map((s) => [s.id, s.icon, s.unknown])).toEqual([
      ['step-0', 'people', false],
      ['step-1', 'check', true],
    ])
    expect(idea.jobFlow[0].who).toEqual(both('Cook'))
    expect(idea.similarBusinesses).toEqual([
      { name: both('Box'), how: both('Sells boxes'), url: 'https://example.com/a' },
    ])
  })

  it('leaves out a step or card missing a language, and a step with an icon it does not know', () => {
    const idea = toIdea({
      jobFlow: {
        steps: [
          step({ who: { en: 'Only English' } }),
          step({ what: { en: 'x', tr: '  ' } }),
          step({ icon: 'rocket' }),
          step({ icon: undefined }),
          null,
          step(),
        ],
      },
      similarBusinesses: { cards: [card({ how: { en: 'x' } }), card({ label: { tr: 'x' } }), card()] },
    })
    expect(idea.jobFlow).toHaveLength(1)
    expect(idea.similarBusinesses).toHaveLength(1)
  })

  it('drops a link that is not https and keeps the card', () => {
    const idea = toIdea({
      similarBusinesses: {
        cards: [
          card({ url: 'http://example.com' }),
          card({ url: 'javascript:alert(1)' }),
          card({ url: 'not a url' }),
          card({ url: 'https://example.com' }),
        ],
      },
    })
    expect(idea.similarBusinesses.map((b) => b.url)).toEqual([undefined, undefined, undefined, 'https://example.com'])
  })

  it('shows nothing for nothing saved or for an answer it cannot read', () => {
    expect(toIdea({ jobFlow: null, similarBusinesses: null })).toEqual({ jobFlow: [], similarBusinesses: [] })
    expect(toIdea(null)).toEqual({ jobFlow: [], similarBusinesses: [] })
    expect(toIdea({ jobFlow: { steps: 'x' }, similarBusinesses: 7 })).toEqual({ jobFlow: [], similarBusinesses: [] })
  })
})

describe('Burak’s read of one output', () => {
  it('reads the number, the content and the date, and null for nothing saved', () => {
    const saved = toSavedOutput('jobFlow', {
      current: { number: 3, content: { steps: [step()] }, createdAt: '2026-12-10T10:00:00Z' },
    })
    expect(saved?.number).toBe(3)
    expect(saved?.content.steps).toHaveLength(1)
    expect(toSavedOutput('jobFlow', { current: null })).toBeNull()
    expect(toSavedOutput('similarBusinesses', { current: { number: 'x', content: {} } })).toBeNull()
  })
})
