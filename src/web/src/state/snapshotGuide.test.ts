// The idea snapshot, the next-conversation guide, the stage and the print version: how the API's
// answers are read, what the editor accepts, and what the demo shows to whom.
import { describe, expect, it } from 'vitest'
import { toGuideContent, toIdea, toSnapshotContent } from '../api/idea'
import { toConversations } from '../api/room'
import { homeMeals } from '../projects/homeMeals'
import { hasPrintContent, printGroups } from '../screens/printRules'
import type { SummaryStatement } from './context'
import { readOutput, saveOutput } from './demoOutputs'
import { conversationsOf, finishActive, ideaOf, setStage, startNext } from './demoRoom'
import { createInitialState } from './demoStore'
import { guideChoices, validateGuide, validateSnapshot } from './outputRules'

const both = (text: string) => ({ en: text, tr: text && `${text} (TR)` })
const none = both('')
const now = new Date('2026-12-11T10:00:00Z')
const viewingAs = (id: string) => ({ ...createInitialState(), signedIn: true, viewAs: id })

describe('what the API sends', () => {
  it('reads a stage and a topic, and leaves out what it does not know', () => {
    const [first, second] = toConversations([
      { number: 1, state: 'finished', stage: 'readyForNext', topic: both('Orders') },
      { number: 2, state: 'active', stage: '80%', topic: { en: 'Only English' } },
    ])
    expect(first).toMatchObject({ stage: 'readyForNext', topic: both('Orders') })
    expect(second).not.toHaveProperty('stage')
    expect(second).not.toHaveProperty('topic')
  })

  it('reads a snapshot only when it is there in every language', () => {
    expect(toIdea({ snapshot: { text: both('Idea') } }).snapshot).toEqual(both('Idea'))
    expect(toIdea({ snapshot: null })).not.toHaveProperty('snapshot')
    expect(toIdea({ snapshot: { text: { en: 'Idea' } } })).not.toHaveProperty('snapshot')
  })

  it('reads removed outputs as empty ones', () => {
    expect(toSnapshotContent({ text: none })).toEqual({ text: none })
    expect(toGuideContent({ conversationNumber: 2, topic: none, questions: [] })).toEqual({
      conversationNumber: 2,
      topic: none,
      questions: [],
    })
    expect(toSnapshotContent({ text: { en: 'x', tr: '' } })).toBeNull()
  })
})

describe('what the editor accepts', () => {
  it('takes an empty snapshot or one in both languages, up to 600 characters', () => {
    expect(validateSnapshot({ text: none })).toEqual({})
    expect(validateSnapshot({ text: { en: 'x', tr: '' } })).toEqual({ 'text.tr': 'textMissing' })
    expect(validateSnapshot({ text: both('x'.repeat(601)) })['text.en']).toBe('textTooLong')
  })

  it('needs a topic for questions, and at most three', () => {
    const guide = { conversationNumber: 1, topic: none, questions: [] }
    expect(validateGuide(guide)).toEqual({})
    expect(validateGuide({ ...guide, questions: [both('Q?')] })['topic.en']).toBe('topicMissing')
    expect(validateGuide({ ...guide, topic: both('T'), questions: Array(4).fill(both('Q?')) }).questions).toBe(
      'tooManyQuestions',
    )
  })

  it('offers the open conversation and the one after the latest', () => {
    expect(guideChoices([{ number: 2, state: 'active' }, { number: 1, state: 'finished' }])).toEqual([
      { number: 2, active: true },
      { number: 3, active: false },
    ])
    expect(guideChoices([{ number: 1, state: 'finished' }])).toEqual([{ number: 2, active: false }])
  })
})

describe('the demo', () => {
  it('shows an owner the topic and never the questions', () => {
    const [conversation] = conversationsOf(viewingAs('elif'), homeMeals.id)
    expect(conversation.topic?.en).toBeTruthy()
    expect(JSON.stringify(conversation)).not.toContain('How does a neighbour ask')
  })

  it('keeps the snapshot after finishing and shows the next conversation its topic', () => {
    let state = viewingAs('burak')
    const guide = { conversationNumber: 2, topic: both('Delivery'), questions: [] }
    state = saveOutput(state, homeMeals.id, 'nextGuide', guide, now)
    const before = ideaOf(state, homeMeals.id).understanding
    state = startNext(finishActive(state, homeMeals.id, now), homeMeals.id, now).state
    expect(ideaOf(state, homeMeals.id).understanding).toEqual(before)
    expect(conversationsOf(state, homeMeals.id)[1].topic).toEqual(both('Delivery'))
    expect(() => saveOutput(state, homeMeals.id, 'nextGuide', { ...guide, conversationNumber: 1 }, now)).toThrow()
  })

  it('keeps each conversation’s guide apart, and an identical save writes nothing', () => {
    const state = viewingAs('burak')
    const next = { conversationNumber: 2, topic: both('Delivery'), questions: [] }
    const saved = saveOutput(state, homeMeals.id, 'nextGuide', next, now)
    expect(readOutput(saved, homeMeals.id, 'nextGuide', 2)?.content).toEqual(next)
    const open = readOutput(saved, homeMeals.id, 'nextGuide', 1)!.content
    expect(open.conversationNumber).toBe(1)
    expect(saveOutput(saved, homeMeals.id, 'nextGuide', open, now)).toBe(saved)
  })

  it('removes the snapshot with an empty save', () => {
    const state = saveOutput(viewingAs('burak'), homeMeals.id, 'ideaSnapshot', { text: none }, now)
    expect(ideaOf(state, homeMeals.id).understanding).toEqual([])
  })

  it('lets only Burak set the stage, and only of the open conversation', () => {
    expect(() => setStage(viewingAs('elif'), homeMeals.id, 1, 'readyForNext')).toThrow()
    const state = setStage(viewingAs('burak'), homeMeals.id, 1, 'readyForNext')
    expect(conversationsOf({ ...state, viewAs: 'elif' }, homeMeals.id)[0].stage).toBe('readyForNext')
    const finished = finishActive(state, homeMeals.id, now)
    expect(() => setStage(finished, homeMeals.id, 1, 'understanding')).toThrow()
  })
})

describe('the print version', () => {
  const empty = { jobFlow: [], understanding: [], similarBusinesses: [] }
  const statement: SummaryStatement = {
    id: 's1',
    group: 'early',
    text: both('Cooks decide'),
    source: 'discussion',
    conversationNumber: 1,
    saidBy: [],
    version: 2,
    confirmedByName: null,
    confirmedAt: null,
    reactions: [
      {
        person: { id: 'u1', name: 'Elif', left: false },
        kind: 'notRight',
        correction: { text: 'OwnerCorrection', language: 'en' },
        earlierText: both('Cooks choose'),
      },
    ],
    sources: [
      {
        messageId: 'm1',
        conversationNumber: 1,
        number: 1,
        authorName: 'Elif',
        authorRole: 'owner',
        authorLeft: false,
        text: 'SecretMessage',
        language: 'en',
        createdAt: '',
        translation: null,
      },
    ],
  }

  it('has something to print only with content or a statement', () => {
    expect(hasPrintContent(empty, false)).toBe(false)
    expect(hasPrintContent(empty, true)).toBe(true)
    expect(hasPrintContent({ ...empty, understanding: [both('Idea')] }, false)).toBe(true)
  })

  it('numbers statements across groups, with answers and corrections but no source message', () => {
    const groups = printGroups([statement, { ...statement, id: 's2', group: 'confirmed', reactions: [] }], 'tr')
    expect(groups.map((group) => [group.group, group.statements[0].number])).toEqual([
      ['confirmed', 1],
      ['early', 2],
    ])
    expect(groups[1].statements[0].reactions).toEqual([
      {
        name: 'Elif',
        kind: 'notRight',
        left: false,
        earlier: 'Cooks choose (TR)',
        correction: { text: 'OwnerCorrection', language: 'en', translation: null },
      },
    ])
    expect(JSON.stringify(groups)).not.toContain('SecretMessage')
  })
})
