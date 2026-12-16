import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { SummaryStatement } from '../state/context'
import { MAX_IDLE_TRANSLATION_READS, POLL_INTERVAL_MS } from '../state/conversationFeed'
import en from '../strings/en'
import tr from '../strings/tr'
import { pendingChecks, reviewOrder, correctionReadDelay, currentReactionOf, formOf, formProblem, metaLine, namable, newForm, ownerCanReact, ownerErrorKey, textFields, toInput } from './summaryRules'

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

describe('owner review order', () => {
  it('puts unchecked wording first on entry and keeps the point in place after saving', () => {
    const mine = { person: { id: 'me', name: 'Ali', left: false }, kind: 'right' as const, earlierText: null, correction: null }
    const rows = [
      statement({ id: 'answered', reactions: [mine] }),
      statement({ id: 'changed', reactions: [{ ...mine, earlierText: { en: 'Old', tr: 'Eski' } }] }),
      statement({ id: 'new' }),
    ]
    const pending = pendingChecks([...rows, statement({ group: 'open' }), statement({ group: 'confirmed' })], 'me')
    expect(pending.map((s) => s.id)).toEqual(['changed', 'new'])
    const onEntry = new Set(pending.map((s) => s.id))
    rows[1].reactions = [mine]
    expect(pendingChecks(rows, 'me')).toEqual([rows[2]])
    expect(pendingChecks(rows, 'someone-else')).toEqual(rows)
    expect(reviewOrder(rows, onEntry).map((s) => s.id)).toEqual(['changed', 'new', 'answered'])
    expect(rows[0].id).toBe('answered')
  })
})

describe('who may react', () => {
  it('is an owner, on an early interpretation only', () => {
    expect(ownerCanReact(statement({ group: 'early' }), false)).toBe(true)
    expect(ownerCanReact(statement({ group: 'confirmed' }), false)).toBe(false)
    expect(ownerCanReact(statement({ group: 'open' }), false)).toBe(false)
    expect(ownerCanReact(statement({ group: 'early' }), true)).toBe(false)
  })

  it.each(['right', 'notRight'] as const)('keeps an earlier %s in history without selecting it again', (kind) => {
    const row = statement({ version: 2, reactions: [{
      person: { id: 'one', name: 'Ali', left: false },
      kind,
      earlierText: { en: 'Earlier', tr: 'Önceki' },
      correction: null,
    }] })
    expect(currentReactionOf(row, 'one')).toBeUndefined()
    expect(row.reactions[0].earlierText?.en).toBe('Earlier')
    row.reactions[0].earlierText = null
    expect(currentReactionOf(row, 'one')?.kind).toBe(kind)
    expect(currentReactionOf(row, 'other')).toBeUndefined()
  })
})

describe('late correction translations', () => {
  it('rechecks a recent correction while the worker detects its language, but leaves older entries alone', () => {
    const updatedAt = '2026-12-13T10:00:00Z'
    const now = Date.parse(updatedAt) + 10_000
    const rows = [statement({ reactions: [{
      person: { id: 'one', name: 'Ali', left: false },
      kind: 'notRight',
      earlierText: null,
      updatedAt,
      correction: { text: 'Her zaman değil.', language: 'en' },
    }] })]
    expect(correctionReadDelay(rows, 'en', 0, now)).toBe(POLL_INTERVAL_MS)
    expect(correctionReadDelay(rows, 'en', MAX_IDLE_TRANSLATION_READS, now)).toBeNull()
    expect(correctionReadDelay(rows, 'en', 0, now + 120_000)).toBeNull()
    rows[0].reactions[0].correction = { text: 'Her zaman değil.', language: 'tr', translation: 'Not always.' }
    expect(correctionReadDelay(rows, 'en', 1, now)).toBeNull()
  })

  it('checks for another language, slows down and stops on success or at the limit', () => {
    const rows = [statement({ reactions: [{
      person: { id: 'one', name: 'Ali', left: false },
      kind: 'notRight',
      earlierText: null,
      correction: { text: 'Her zaman değil.', language: 'tr' },
    }] })]
    expect(correctionReadDelay(rows, 'tr', 0)).toBeNull()
    expect(correctionReadDelay(rows, 'en', 0)).toBe(POLL_INTERVAL_MS)
    expect(correctionReadDelay(rows, 'en', 1)).toBeGreaterThan(POLL_INTERVAL_MS)
    expect(correctionReadDelay(rows, 'en', MAX_IDLE_TRANSLATION_READS)).toBeNull()
    rows[0].reactions[0].correction!.translation = 'Not always.'
    expect(correctionReadDelay(rows, 'en', 2)).toBeNull()
  })
})

describe('the add and edit form', () => {
  it('has one box per language, from the languages module, and needs all of them', () => {
    expect(textFields().map((field) => field.label)).toEqual(['English', 'Türkçe'])
    const form = newForm('early')
    expect(formProblem(form)).toBe('missing')
    expect(formProblem({ ...form, text: { en: 'A', tr: '  ' } })).toBe('missing')
    expect(formProblem({ ...form, text: { en: 'A', tr: 'B' } })).toBeNull()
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
    expect(metaLine(statement({ source: 'inPerson' }), en)).toBe('Source: said in person')
    expect(metaLine(statement({ conversationNumber: null }), tr)).toBe('Kaynak: sohbet')
  })
})

describe('what an owner is told', () => {
  it('reads a vanished statement as changed, and keeps other refusals’ own text', () => {
    expect(ownerErrorKey(new ApiError(404, null))).toBe('summaryChanged')
    expect(ownerErrorKey(new ApiError(409, 'not_early'))).toBe('summaryChanged')
    expect(ownerErrorKey(new ApiError(409, 'statement_changed'))).toBe('summaryChanged')
    expect(ownerErrorKey(new ApiError(429, null))).toBe('tooManyTries')
    expect(ownerErrorKey(new Error('x'))).toBe('generic')
  })
})
