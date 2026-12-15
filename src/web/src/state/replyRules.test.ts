import { describe, expect, it } from 'vitest'
import { composeReply, draftStatus, emptyReply, restoreReply, toggleAnswer } from './replyRules'
import { MAX_MESSAGE_LENGTH } from './roomRules'

const choice = { messageId: 'm1', optionId: 'o1' }
const answer = { number: 1, text: 'Before 10', choice }
const plain = { number: 1, text: 'My reply', choice: null }
const carried = { number: 2, text: 'Older text' }

describe('restoring a discussion reply', () => {
  it('keeps in-memory edits in the same conversation, even with an older saved draft', () => {
    expect(restoreReply(1, answer, plain, carried)).toEqual(answer)
  })

  it('prefers the saved selection in the destination, even without a note', () => {
    const saved = { text: '', choice }
    expect(restoreReply(3, plain, saved, carried)).toEqual({ ...saved, number: 3 })
  })

  it('carries only plain text and never detaches an answer note', () => {
    expect(restoreReply(3, plain, emptyReply, carried)).toEqual(plain)
    expect(restoreReply(3, answer, emptyReply, carried)).toEqual({ ...carried, choice: null })
    expect(restoreReply(3, answer, emptyReply, null)).toEqual(emptyReply)
  })

  it('shows carried text but keeps a finished answer with its question', () => {
    expect(draftStatus(plain, 2, true, null).carried).toBe(true)
    expect(draftStatus(answer, 2, true, null)).toMatchObject({ choice: null, carried: false, stranded: false })
    expect(draftStatus({ ...answer, text: '' }, 1, false, null)).toMatchObject({ choice, stranded: true })
  })

  it('keeps a refused conversation closed after discard until the feed catches up', () => {
    expect(draftStatus(answer, 1, true, 1)).toMatchObject({ composerShown: false, stranded: true })
    expect(draftStatus(emptyReply, 1, true, 1)).toMatchObject({ composerShown: false, stranded: false })
    expect(draftStatus(emptyReply, 2, true, 1).composerShown).toBe(true)
  })
})

describe('choosing and sending', () => {
  const owner = {
    composerShown: true, isConsultant: false, off: false, mention: false, sending: false, chosenLabel: null,
  }

  it('deselects only the same option on the same question', () => {
    expect(toggleAnswer(null, choice)).toEqual(choice)
    expect(toggleAnswer(choice, { ...choice })).toBeNull()
    expect(toggleAnswer({ ...choice, messageId: 'm2' }, choice)).toEqual(choice)
    expect(toggleAnswer({ ...choice, optionId: 'o2' }, choice)).toEqual(choice)
  })

  it('blocks a detached note until both ids resolve, and sends the chosen answer without a mention', () => {
    const asking = { ...owner, mention: true }
    expect(composeReply(answer, asking)).toMatchObject({ unresolved: true, canSend: false, canAsk: false })
    expect(composeReply(answer, { ...asking, chosenLabel: 'Saturday' })).toMatchObject({
      canSend: true, asking: false, outgoing: 'Saturday\nBefore 10',
    })
  })

  it('offers the mention only to owners when the assistant is available', () => {
    const asking = { ...owner, mention: true }
    expect(composeReply(plain, asking).outgoing).toBe('@Lead My reply')
    for (const context of [{ ...asking, off: true }, { ...asking, isConsultant: true }]) {
      expect(composeReply(plain, context)).toMatchObject({ canAsk: false, asking: false, outgoing: 'My reply' })
    }
  })

  it('blocks an empty, closed, in-flight or oversized reply', () => {
    expect(composeReply(emptyReply, owner).canSend).toBe(false)
    expect(composeReply(plain, { ...owner, composerShown: false }).canSend).toBe(false)
    expect(composeReply(plain, { ...owner, sending: true }).canSend).toBe(false)
    const full = { ...plain, text: 'a'.repeat(MAX_MESSAGE_LENGTH) }
    expect(composeReply(full, owner).canSend).toBe(true)
    expect(composeReply(full, { ...owner, mention: true }).canSend).toBe(false)
  })
})
