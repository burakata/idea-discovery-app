import { describe, expect, it } from 'vitest'
import type { RoomMessage, SummaryReaction, SummaryStatement } from '../state/context'
import { ownerStep } from './ideaRules'

const active = { state: 'active', number: 1 } as const
const finished = { state: 'finished', number: 1 } as const
const question: RoomMessage = {
  id: 'm', authorId: 'ai', authorRole: 'assistant', authorName: '', authorLeft: false,
  text: 'Who would you help?', language: 'en', translation: null, createdAt: '',
}
const answer: RoomMessage = { ...question, authorId: 'me', authorRole: 'owner', text: 'Local shops.' }
const statement: SummaryStatement = {
  id: 's', group: 'early', text: { en: 'A', tr: 'B' }, source: 'discussion',
  conversationNumber: 1, version: 2, saidBy: [], confirmedAt: null, confirmedByName: null, reactions: [],
}
const reaction: SummaryReaction = {
  person: { id: 'me', name: 'Tom', left: false }, kind: 'notRight', correction: null, earlierText: null,
}

describe('the next step on an owner’s idea page', () => {
  it('puts an unsent reply first without needing to load messages or the summary', () => {
    expect(ownerStep('me', active, true, undefined, undefined).kind).toBe('resume')
  })

  it('offers a published question before a summary check, unless the conversation moved on', () => {
    const step = ownerStep('me', active, false, [question], [statement])
    expect(step).toEqual({ kind: 'question', message: question })
    expect(ownerStep('me', active, false, [question, answer], [statement]).kind).toBe('check')
    expect(ownerStep('me', active, false, [question, answer], []).kind).toBe('caughtUp')
    expect(ownerStep('me', active, false, [{ ...question, authorRole: 'consultant' }], []).kind).toBe('question')
    expect(ownerStep('me', active, false, [{ ...question, authorRole: 'owner' }], []).kind).toBe('continue')
  })

  it('checks who answered an option rather than assuming one reply covers everybody', () => {
    const multi = { ...question, text: 'Pick one.', question: {
      options: [], answers: [{ authorId: 'me', authorName: 'Tom', optionId: 'o', messageId: 'a' }],
    } }
    expect(ownerStep('me', active, false, [multi], []).kind).toBe('continue')
    expect(ownerStep('other', active, false, [multi], []).kind).toBe('question')
  })

  it('counts only early points still awaiting this owner on the current wording', () => {
    const rows: SummaryStatement[] = [
      { ...statement, group: 'confirmed' }, { ...statement, group: 'open' },
      { ...statement, reactions: [reaction] },
      { ...statement, reactions: [{ ...reaction, earlierText: statement.text }] },
    ]
    expect(ownerStep('me', active, false, [], rows)).toEqual({ kind: 'check', count: 1 })
    expect(ownerStep('other', active, false, [], rows)).toEqual({ kind: 'check', count: 2 })
  })

  it('offers first-time guidance only in a known empty first conversation', () => {
    expect(ownerStep('me', active, false, [], []).kind).toBe('start')
    expect(ownerStep('me', { ...active, number: 2 }, false, [], []).kind).toBe('continue')
    expect(ownerStep('me', active, false, undefined, []).kind).toBe('loading')
    expect(ownerStep('me', active, false, null, []).kind).toBe('continue')
    expect(ownerStep('me', active, false, [answer], null).kind).toBe('continue')
  })

  it('offers only reading or a summary check when there is nowhere to write', () => {
    expect(ownerStep('me', finished, true, [question], []).kind).toBe('read')
    expect(ownerStep('me', finished, false, undefined, [statement]).kind).toBe('check')
    expect(ownerStep('me', undefined, false, undefined, []).kind).toBe('summary')
  })
})
