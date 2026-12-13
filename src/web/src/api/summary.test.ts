import { describe, expect, it } from 'vitest'
import { ApiError } from './client'
import { toStatement, toStatementBody, toStatements } from './summary'

// One read, as SummaryEndpoints.Read gives it.
const row = {
  id: 's1',
  group: 'confirmed',
  text: { en: 'Cooks decide what to make.', tr: 'Yemek yapan kendisi karar verir.' },
  source: 'inPerson',
  conversationNumber: 2,
  saidBy: [
    { id: 'u1', name: 'Tom', left: false },
    { id: 'u2', name: '', left: true },
  ],
  version: 3,
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-02T10:00:00Z',
  confirmedAt: '2026-12-03T10:00:00Z',
  confirmedByName: 'Burak',
  reactions: [
    {
      personId: 'u1',
      name: 'Tom',
      left: false,
      kind: 'notRight',
      correction: { text: 'Not always.', language: 'en' },
      earlierText: { en: 'Old words.', tr: 'Eski sözler.' },
      updatedAt: '2026-12-01T11:00:00Z',
    },
    { personId: 'u3', name: 'Elif', left: true, kind: 'right', correction: null, earlierText: null },
  ],
}

describe('a statement from the API', () => {
  it('becomes the client’s statement, with earlier wording, who left and who confirmed', () => {
    expect(toStatement(row)).toEqual({
      id: 's1',
      group: 'confirmed',
      text: row.text,
      source: 'inPerson',
      conversationNumber: 2,
      saidBy: [
        { id: 'u1', name: 'Tom', left: false },
        { id: 'u2', name: '', left: true },
      ],
      version: 3,
      confirmedByName: 'Burak',
      confirmedAt: '2026-12-03T10:00:00Z',
      reactions: [
        {
          person: { id: 'u1', name: 'Tom', left: false },
          kind: 'notRight',
          updatedAt: '2026-12-01T11:00:00Z',
          correction: { text: 'Not always.', language: 'en' },
          earlierText: { en: 'Old words.', tr: 'Eski sözler.' },
        },
        { person: { id: 'u3', name: 'Elif', left: true }, kind: 'right', correction: null, earlierText: null },
      ],
    })
  })

  it('keeps a correction’s translation when it is text, and drops it when empty or missing', () => {
    const withTranslation = (translation: unknown) =>
      toStatement({ ...row, reactions: [{ ...row.reactions[0], correction: { text: 'Not always.', language: 'en', translation } }] })
        ?.reactions[0].correction
    expect(withTranslation('Her zaman değil.')).toEqual({ text: 'Not always.', language: 'en', translation: 'Her zaman değil.' })
    expect(withTranslation('')).toEqual({ text: 'Not always.', language: 'en' })
    expect(withTranslation(null)).toEqual({ text: 'Not always.', language: 'en' })
    expect(withTranslation(undefined)).toEqual({ text: 'Not always.', language: 'en' })
  })

  it('has no confirmation and no conversation when the API says none', () => {
    const early = toStatement({ ...row, group: 'early', conversationNumber: null, confirmedAt: null, confirmedByName: null })
    expect(early).toMatchObject({ group: 'early', conversationNumber: null, confirmedAt: null, confirmedByName: null })
  })

  it('leaves out what it cannot trust: an unknown group or source, or a missing language', () => {
    expect(toStatement({ ...row, group: 'approved' })).toBeNull()
    expect(toStatement({ ...row, source: 'rumour' })).toBeNull()
    expect(toStatement({ ...row, text: { en: 'Only English' } })).toBeNull()
    expect(toStatement({ ...row, text: { en: 'x', tr: ' ' } })).toBeNull()
    expect(toStatement({ ...row, id: '' })).toBeNull()
    expect(toStatement({ ...row, version: undefined })).toBeNull()
    expect(toStatement({ ...row, version: 0 })).toBeNull()
    expect(toStatement(null)).toBeNull()
  })

  it('drops a reaction of an unknown kind, never showing it as an answer', () => {
    const kept = toStatement({ ...row, reactions: [{ ...row.reactions[0], kind: 'maybe' }, row.reactions[1]] })
    expect(kept?.reactions.map((r) => r.person.id)).toEqual(['u3'])
  })

  it('refuses an answer that is not a list of statements', () => {
    expect(() => toStatements({})).toThrow(ApiError)
    expect(toStatements({ statements: [row, { ...row, id: 's2', group: 'x' }] })).toHaveLength(1)
  })
})

describe('the body of an add or an edit', () => {
  it('leaves out what was not given', () => {
    const text = { en: 'A', tr: 'B' }
    expect(toStatementBody({ text, source: 'onPaper' })).toEqual({ text, source: 'onPaper' })
    expect(toStatementBody({ text, group: 'open', source: 'discussion', saidBy: [] })).toEqual({
      text,
      group: 'open',
      source: 'discussion',
      saidBy: [],
    })
  })
})
