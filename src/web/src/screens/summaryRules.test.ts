import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { SummaryStatement } from '../state/context'
import en from '../strings/en'
import tr from '../strings/tr'
import { formOf, formProblem, metaLine, namable, newForm, ownerCanReact, ownerErrorKey, textFields, toInput } from './summaryRules'

const statement = (over: Partial<SummaryStatement> = {}): SummaryStatement => ({
  id: 's1',
  group: 'early',
  text: { en: 'A', tr: 'B' },
  source: 'discussion',
  conversationNumber: 2,
  saidBy: [],
  version: 1,
  confirmedByName: null,
  confirmedAt: null,
  reactions: [],
  ...over,
})

describe('who may react', () => {
  it('is an owner, on an early interpretation only', () => {
    expect(ownerCanReact(statement({ group: 'early' }), false)).toBe(true)
    expect(ownerCanReact(statement({ group: 'confirmed' }), false)).toBe(false)
    expect(ownerCanReact(statement({ group: 'open' }), false)).toBe(false)
    expect(ownerCanReact(statement({ group: 'early' }), true)).toBe(false)
  })
})

describe('the add and edit form', () => {
  it('has one box per language, from the languages module, and needs all of them', () => {
    expect(textFields().map((field) => field.label)).toEqual(['English', 'Türkçe'])
    const form = newForm('early')
    expect(formProblem(form)).toBe('missing')
    expect(formProblem({ ...form, text: { en: 'A', tr: '  ' } })).toBe('missing')
    expect(formProblem({ ...form, text: { en: 'A', tr: 'B' } })).toBeNull()
    expect(formProblem({ ...form, text: { en: 'A', tr: 'B'.repeat(1001) } })).toBe('tooLong')
  })

  it('sends trimmed text, and leaves the group out for a confirmed statement', () => {
    const form = { ...newForm('open'), text: { en: ' A ', tr: ' B ' }, saidBy: ['u1'] }
    expect(toInput(form)).toEqual({ text: { en: 'A', tr: 'B' }, group: 'open', source: 'discussion', saidBy: ['u1'] })
    expect(toInput(form, true)).not.toHaveProperty('group')
  })

  it('starts an edit from the statement’s own words, source and speakers', () => {
    const form = formOf(statement({ group: 'open', source: 'onPaper', saidBy: [{ id: 'u1', name: 'Tom', left: false }] }))
    expect(form).toEqual({ text: { en: 'A', tr: 'B' }, group: 'open', source: 'onPaper', saidBy: ['u1'] })
  })
})

describe('who Burak can name', () => {
  it('is the owners now, plus anyone already named who has left', () => {
    const members = [
      { userId: 'b', displayName: 'Burak', role: 'consultant' as const },
      { userId: 'u1', displayName: 'Tom', role: 'owner' as const },
    ]
    const named = [
      { id: 'u1', name: 'Tom', left: false },
      { id: 'u9', name: 'Ali', left: true },
    ]
    expect(namable(members, named)).toEqual([
      { id: 'u1', name: 'Tom', left: false },
      { id: 'u9', name: 'Ali', left: true },
    ])
  })
})

describe('what the card says', () => {
  it('names the source and the conversation, and who said it, in both languages', () => {
    const said = statement({ saidBy: [{ id: 'u1', name: 'Tom', left: false }] })
    expect(metaLine(said, en)).toBe('Source: conversation 2 · Said by Tom')
    expect(metaLine(said, tr)).toBe('Kaynak: görüşme 2 · Söyleyen: Tom')
    expect(metaLine(statement({ source: 'inPerson' }), en)).toBe('Source: in person')
    expect(metaLine(statement({ conversationNumber: null }), tr)).toBe('Kaynak: sohbet')
  })
})

describe('what an owner is told', () => {
  it('reads a vanished statement as changed, and keeps other refusals’ own text', () => {
    expect(ownerErrorKey(new ApiError(404, null))).toBe('summaryChanged')
    expect(ownerErrorKey(new ApiError(409, 'not_early'))).toBe('summaryChanged')
    expect(ownerErrorKey(new ApiError(429, null))).toBe('tooManyTries')
    expect(ownerErrorKey(new Error('x'))).toBe('generic')
  })
})
