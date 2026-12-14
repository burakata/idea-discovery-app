import { describe, expect, it } from 'vitest'
import { toDraft } from '../api/drafts'
import { toMessage } from '../api/room'
import { projects } from '../projects'
import { createDraftActions, createInitialState, createRoomActions, reducer } from './demoStore'
import { answerText, cleanOptions, selectedOption } from './questionRules'

const given = { id: 'o1', kind: 'given', text: { en: 'Collect', tr: 'Gel al' } }
const other = { id: 'o2', kind: 'given', text: { en: 'Delivery', tr: 'Teslimat' } }
const undecided = { id: 'o3', kind: 'notDecided' }

const row = (options: unknown[], answers: unknown[] = []) => ({
  id: 'm1',
  authorKind: 'assistant',
  text: 'How?',
  language: 'en',
  question: { options, answers },
})

describe('a question from the API', () => {
  it('keeps the options and answers, dropping kinds and answers it does not know', () => {
    const answers = [
      { authorId: 'u1', authorName: 'Tom', optionId: 'o3', messageId: 'm2' },
      { authorId: 'u2', authorName: 'Elif', optionId: 'unknown', messageId: 'm3' },
    ]
    const question = toMessage(row([given, other, { id: 'x', kind: 'later' }, undecided], answers))?.question
    expect(question?.options.map((option) => option.kind)).toEqual(['given', 'given', 'notDecided'])
    expect(question?.answers).toEqual([answers[0]])
  })

  it('shows a plain message with fewer than two given options', () => {
    const message = toMessage(row([given, { ...other, text: { en: 'Only English' } }, undecided]))
    expect(message?.text).toBe('How?')
    expect(message?.question).toBeUndefined()
  })

  it('reads the option an answer chose, from a person only', () => {
    const answer = { id: 'm2', authorKind: 'person', authorId: 'u1', text: 'Collect', answersOption: 'o1' }
    expect(toMessage(answer)?.answersOption).toBe('o1')
    expect(toMessage({ ...answer, authorKind: 'assistant' })?.answersOption).toBeUndefined()
  })

  it('reads a draft’s options only when they are whole', () => {
    const draft = { id: 'd1', state: 'ready' }
    expect(toDraft({ ...draft, options: [given.text, other.text] })?.options).toEqual([given.text, other.text])
    expect(toDraft({ ...draft, options: [given.text] })?.options).toBeUndefined()
    expect(cleanOptions([given.text, { en: ' ', tr: 'x' }])).toBeNull()
  })
})

describe('an answer’s text', () => {
  it('restores a choice only when both the question and the option are present', () => {
    const messages = [toMessage(row([given, other]))!]
    const choice = { messageId: 'm1', optionId: 'o1' }
    expect(selectedOption(messages, choice)?.text).toEqual(given.text)
    expect(selectedOption([], choice)).toBeUndefined()
    expect(selectedOption(messages, { ...choice, messageId: 'different' })).toBeUndefined()
    expect(selectedOption(messages, { ...choice, optionId: 'removed' })).toBeUndefined()
  })

  it('is the label, with the note on a new line when there is one', () => {
    expect(answerText('Not decided', '  ')).toBe('Not decided')
    expect(answerText('Not decided', ' We have not talked about it. ')).toBe('Not decided\nWe have not talked about it.')
  })
})

describe('answering in the demo', () => {
  const home = projects[0]
  const demoAs = (viewer: string) => {
    const latest = { current: reducer(createInitialState(), { type: 'viewAs', id: viewer }) }
    return {
      latest,
      room: createRoomActions(latest, () => {}, (run) => run()),
      drafts: createDraftActions(latest, () => {}),
    }
  }
  const question = async (demo: ReturnType<typeof demoAs>) =>
    (await demo.room.readMessages(home.id, 1)).messages.find((message) => message.question)!

  it('keeps each person’s newest answer, oldest first, and updates the question already read', async () => {
    const demo = demoAs('tom')
    const before = await demo.room.readMessages(home.id, 1)
    const asked = await question(demo)
    expect(asked.question!.answers.map((answer) => answer.authorId)).toEqual(['elif'])

    const undecidedId = asked.question!.options.find((option) => option.kind === 'notDecided')!.id
    const summary = () => structuredClone(demo.latest.current.rooms[home.id].statements)
    const statementsBefore = summary()
    await demo.room.postMessage(home.id, 1, 'Not decided', undecidedId)

    const after = await demo.room.readMessages(home.id, 1, before.cursor)
    expect(after.messages[0].answersOption).toBe(undecidedId)
    expect(after.updated?.map((message) => message.id)).toEqual([asked.id])
    expect(after.updated?.[0].question!.answers.map((answer) => answer.authorId)).toEqual(['elif', 'tom'])
    // An answer is never a decision: no statement is added, confirmed or reacted to.
    expect(summary()).toEqual(statementsBefore)
  })

  it('refuses an option that is not of a question in this conversation', async () => {
    const demo = demoAs('tom')
    await expect(demo.room.postMessage(home.id, 1, 'Not decided', 'elsewhere')).rejects.toMatchObject({ status: 400 })
  })

  it('posts Burak’s edited options with the draft, or none', async () => {
    const edited = [
      { en: 'One', tr: 'Bir' },
      { en: 'Two', tr: 'İki' },
    ]
    const demo = demoAs('burak')
    const [draft] = await demo.drafts.listDrafts(home.id)
    await expect(demo.drafts.approveDraft(home.id, draft.id, undefined, [edited[0]])).rejects.toMatchObject({ status: 400 })
    await demo.drafts.approveDraft(home.id, draft.id, undefined, edited)
    const posted = (await demo.room.readMessages(home.id, 1)).messages.at(-1)!
    expect(posted.question!.options.map((option) => option.kind)).toEqual(['given', 'given', 'somethingElse', 'notDecided'])
  })
})
