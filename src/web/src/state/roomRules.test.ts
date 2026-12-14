import { describe, expect, it } from 'vitest'
import type { ConversationSummary, Room } from './context'
import { conversationToShow, hasDiscussion, participantCount, participantRows, roomPath, shownConversation, showsAfterSend, withLeadAsk, keptOnFinish, MAX_MESSAGE_LENGTH, outgoingMessage } from './roomRules'

const conversation = (number: number, state: ConversationSummary['state']): ConversationSummary => ({
  number,
  state,
  startedAt: '2026-11-10T10:00:00Z',
  finishedAt: state === 'finished' ? '2026-11-19T10:00:00Z' : null,
})

describe('asking the assistant with the button', () => {
  it('puts @Lead in front only while it is pressed', () => {
    expect(withLeadAsk('What next?', true)).toBe('@Lead What next?')
    expect(withLeadAsk('What next?', false)).toBe('What next?')
  })

  it('does not add a second mention, and never sends the mention alone', () => {
    expect(withLeadAsk('Thanks @lead, what next?', true)).toBe('Thanks @lead, what next?')
    expect(withLeadAsk('', true)).toBe('')
  })
})

describe('what the message box sends and keeps', () => {
  it('sends the chosen answer with its note, without @Lead', () => {
    expect(outgoingMessage(' Mostly evenings. ', 'Nearby', true).text).toBe('Nearby\nMostly evenings.')
    expect(outgoingMessage('', 'Nearby', false).text).toBe('Nearby')
    expect(outgoingMessage(' Hello ', null, true).text).toBe('@Lead Hello')
    expect(outgoingMessage('  ', null, true).text).toBe('')
  })

  it('counts the label or the prefix in the length limit', () => {
    const full = 'a'.repeat(MAX_MESSAGE_LENGTH)
    expect(outgoingMessage(full, null, false).tooLong).toBe(false)
    expect(outgoingMessage(full, null, true).tooLong).toBe(true)
    expect(outgoingMessage(full, 'Nearby', false).tooLong).toBe(true)
  })

  it('keeps the chosen answer in the text of a finished conversation', () => {
    expect(keptOnFinish('A note', 'Nearby')).toBe('Nearby\nA note')
    expect(keptOnFinish('', 'Nearby')).toBe('Nearby')
    expect(keptOnFinish('A note', null)).toBe('A note')
  })
})

describe('roomPath', () => {
  it('opens the room, and its sections, under /projects', () => {
    expect(roomPath('g1')).toBe('/projects/g1')
    expect(roomPath('g1', 'summary')).toBe('/projects/g1/summary')
  })

  it('keeps an odd project id inside one path segment', () => {
    expect(roomPath('a/b ?')).toBe('/projects/a%2Fb%20%3F')
  })
})

describe('the conversation the header names', () => {
  it('is the active one, even when an older one is listed after it', () => {
    expect(shownConversation([conversation(1, 'finished'), conversation(2, 'active')])?.number).toBe(2)
    expect(shownConversation([conversation(2, 'active'), conversation(1, 'finished')])?.number).toBe(2)
  })

  it('is the latest one when none is active', () => {
    const shown = shownConversation([conversation(1, 'finished'), conversation(3, 'finished'), conversation(2, 'finished')])
    expect(shown).toMatchObject({ number: 3, state: 'finished' })
  })

  it('is nothing when there are no conversations', () => {
    expect(shownConversation([])).toBeUndefined()
  })
})

describe('whether a room has a Discussion', () => {
  const room = (conversations: ConversationSummary[]) => ({ conversations }) as Room

  it('has one in the demo when the room has any conversation, finished ones included', () => {
    expect(__DEMO__).toBe(true)
    expect(hasDiscussion(room([conversation(1, 'active')]))).toBe(true)
    expect(hasDiscussion(room([conversation(1, 'finished')]))).toBe(true)
  })

  it('has none without a conversation', () => {
    expect(hasDiscussion(room([]))).toBe(false)
  })
})

describe('the conversation the Discussion shows', () => {
  const list = [conversation(1, 'finished'), conversation(2, 'finished'), conversation(3, 'active')]

  it('is the active one when the address names none', () => {
    expect(conversationToShow(list, null)).toBe(3)
  })

  it('is the latest finished one when none is active', () => {
    expect(conversationToShow(list.slice(0, 2), null)).toBe(2)
  })

  it('is the one the address names, when the room has it', () => {
    expect(conversationToShow(list, '1')).toBe(1)
  })

  it('falls back to the default for an address that names nothing real', () => {
    for (const requested of ['9', '0', '-1', 'abc', '', '2.5', '1e0']) {
      expect(conversationToShow(list, requested), requested).toBe(3)
    }
  })

  it('is nothing in a room with no conversation', () => {
    expect(conversationToShow([], null)).toBeUndefined()
    expect(conversationToShow([], '1')).toBeUndefined()
  })
})

describe('the line shown after an owner sends', () => {
  const owner = { id: 'u1', isConsultant: false }

  it('shows only to the owner whose message is the last one, in a conversation they can write in', () => {
    expect(showsAfterSend(owner, true, { authorId: 'u1' })).toBe(true)
    // Someone else, or the assistant, wrote last: nothing is promised or implied.
    expect(showsAfterSend(owner, true, { authorId: 'u2' })).toBe(false)
    expect(showsAfterSend(owner, true, { authorId: 'assistant' })).toBe(false)
    expect(showsAfterSend(owner, true, undefined)).toBe(false)
    expect(showsAfterSend(owner, false, { authorId: 'u1' })).toBe(false)
  })

  it('never shows to Burak or to nobody', () => {
    expect(showsAfterSend({ id: 'b', isConsultant: true }, true, { authorId: 'b' })).toBe(false)
    expect(showsAfterSend(null, true, { authorId: 'u1' })).toBe(false)
  })
})

describe('the number on the participants button', () => {
  const member = (userId: string, role: 'consultant' | 'owner') => ({ userId, displayName: userId, role })
  const room = { members: [member('b', 'consultant'), member('e', 'owner'), member('t', 'owner')] } as unknown as Room

  it('counts the people and the AI assistant, as many rows as the list shows', () => {
    expect(participantRows(room)).toHaveLength(3)
    expect(participantCount(room)).toBe(4)
  })
})
