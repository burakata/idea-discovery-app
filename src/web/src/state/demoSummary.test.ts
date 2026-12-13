import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import { projects } from '../projects'
import type { SummaryInput } from './context'
import { createInitialState, createSummaryActions, reducer } from './demoStore'
import type { AppState } from './types'

const home = projects[0]

function demoAs(viewer: string, state: AppState = createInitialState()) {
  const latest = { current: reducer(state, { type: 'viewAs', id: viewer }) }
  const actions = createSummaryActions(latest, () => {})
  const as = (id: string) => {
    latest.current = reducer(latest.current, { type: 'viewAs', id })
  }
  const leave = (id: string) => {
    const members = latest.current.members
    latest.current = {
      ...latest.current,
      members: { ...members, [home.id]: members[home.id].filter((member) => member.userId !== id) },
    }
  }
  return { latest, actions, as, leave }
}

async function refusal(run: Promise<unknown>): Promise<ApiError> {
  try {
    await run
  } catch (failure) {
    if (failure instanceof ApiError) return failure
  }
  throw new Error('expected a refusal')
}

const find = async (demo: ReturnType<typeof demoAs>, id: string) =>
  (await demo.actions.loadSummary(home.id)).find((statement) => statement.id === id)

const input = (over: Partial<SummaryInput> = {}): SummaryInput => ({
  text: { en: 'Cooks may sell on weekends.', tr: 'Yemek yapanlar hafta sonu satabilir.' },
  group: 'early',
  source: 'discussion',
  ...over,
})

describe('the demo’s summary as the API would give it', () => {
  it('shows each case: said by an owner, from a meeting, reworded with an answer to the earlier words', async () => {
    const demo = demoAs('elif')
    const list = await demo.actions.loadSummary(home.id)
    expect((await find(demo, 'cook-chooses'))?.saidBy).toEqual([{ id: 'tom', name: 'Tom Bennett', left: false }])
    expect((await find(demo, 'start-small'))?.source).toBe('inPerson')
    const reworded = list.find((statement) => statement.id === 'nearby-customers')
    expect(reworded?.version).toBe(2)
    expect(reworded?.reactions[0].earlierText?.en).toBe('Customers are mostly people who live nearby.')
    // An answer given to the current words carries no earlier wording.
    expect(list.find((s) => s.id === 'neighbours-buy')?.reactions.every((r) => r.earlierText === null)).toBe(true)
  })

  it('carries the seeded correction’s translation', async () => {
    const order = await find(demoAs('elif'), 'order-ahead')
    const tom = order?.reactions.find((r) => r.person.id === 'tom')
    expect(tom?.correction?.language).toBe('en')
    expect(tom?.correction?.translation).toMatch(/^Her zaman bir gün/)
  })

  it('marks a person who has left the project, on a reaction and on a statement', async () => {
    const demo = demoAs('burak')
    demo.leave('tom')
    const order = await find(demo, 'order-ahead')
    expect(order?.reactions.find((r) => r.person.id === 'tom')?.person.left).toBe(true)
    expect(order?.reactions.find((r) => r.person.id === 'elif')?.person.left).toBe(false)
    expect((await find(demo, 'cook-chooses'))?.saidBy[0].left).toBe(true)
  })
})

describe('owners react only to early interpretations', () => {
  it('records an answer, and takes it back', async () => {
    const demo = demoAs('tom')
    const after = await demo.actions.reactToStatement(home.id, 'small-portions', 1, 'right')
    expect(after.reactions).toHaveLength(1)
    expect(after.reactions[0]).toMatchObject({ kind: 'right', person: { id: 'tom' }, correction: null })
    const cleared = await demo.actions.clearReaction(home.id, 'small-portions', 1)
    expect(cleared.reactions).toEqual([])
  })

  it('refuses an answer on an open question, and on a confirmed statement', async () => {
    const demo = demoAs('burak')
    await demo.actions.confirmStatement(home.id, 'small-portions')
    demo.as('tom')
    for (const id of ['how-ordered', 'small-portions']) {
      const failure = await refusal(demo.actions.reactToStatement(home.id, id, 1, 'right'))
      expect([failure.status, failure.code]).toEqual([409, 'not_early'])
      expect((await find(demo, id))?.reactions).toEqual([])
    }
  })

  it('keeps the reactions as they were once Burak confirms', async () => {
    const demo = demoAs('burak')
    const before = (await find(demo, 'order-ahead'))?.reactions
    const confirmed = await demo.actions.confirmStatement(home.id, 'order-ahead')
    expect(confirmed.group).toBe('confirmed')
    expect(confirmed.reactions).toEqual(before)
    demo.as('elif')
    expect((await refusal(demo.actions.clearReaction(home.id, 'order-ahead', 1))).code).toBe('not_early')
    expect((await find(demo, 'order-ahead'))?.reactions).toEqual(before)
  })

  it('takes a correction with "not right" only, trimmed, in the writer’s language', async () => {
    const demo = demoAs('elif')
    demo.latest.current = reducer(demo.latest.current, { type: 'language', lang: 'tr' })
    const after = await demo.actions.reactToStatement(home.id, 'small-portions', 1, 'notRight', '  Daha çok.  ')
    expect(after.reactions[0].correction).toEqual({ text: 'Daha çok.', language: 'tr' })
    expect((await refusal(demo.actions.reactToStatement(home.id, 'small-portions', 1, 'right', 'No'))).status).toBe(400)
    // A blank correction is no correction, as in the API.
    const blank = await demo.actions.reactToStatement(home.id, 'small-portions', 1, 'notRight', '   ')
    expect(blank.reactions[0]).toMatchObject({ kind: 'notRight', correction: null })
  })

  it('changes an answer in place: "right" instead of "not right" drops the correction', async () => {
    const demo = demoAs('tom')
    const after = await demo.actions.reactToStatement(home.id, 'order-ahead', 1, 'right')
    const mine = after.reactions.filter((r) => r.person.id === 'tom')
    expect(mine).toHaveLength(1)
    expect(mine[0]).toMatchObject({ kind: 'right', correction: null })
  })

  it('refuses Burak an answer, and an owner who is not in the project every call', async () => {
    const consultant = demoAs('burak')
    const failure = await refusal(consultant.actions.reactToStatement(home.id, 'small-portions', 1, 'right'))
    expect([failure.status, failure.code]).toEqual([403, 'consultant_cannot_react'])
    const outsider = demoAs('tom')
    outsider.leave('tom')
    expect((await refusal(outsider.actions.loadSummary(home.id))).status).toBe(404)
    expect((await refusal(outsider.actions.reactToStatement(home.id, 'small-portions', 1, 'right'))).status).toBe(404)
  })
})

describe('only Burak changes statements', () => {
  it('refuses an owner every change and leaves the summary as it was', async () => {
    const demo = demoAs('elif')
    const before = await demo.actions.loadSummary(home.id)
    const calls = [
      demo.actions.addStatement(home.id, input()),
      demo.actions.confirmStatement(home.id, 'small-portions'),
      demo.actions.editStatement(home.id, 'small-portions', input()),
      demo.actions.removeStatement(home.id, 'small-portions'),
    ]
    for (const call of calls) expect((await refusal(call)).status).toBe(403)
    expect(await demo.actions.loadSummary(home.id)).toEqual(before)
  })

  it('confirms an early interpretation with who and when, and nothing else', async () => {
    const demo = demoAs('burak')
    const confirmed = await demo.actions.confirmStatement(home.id, 'small-portions')
    expect(confirmed).toMatchObject({ group: 'confirmed', confirmedByName: 'Burak' })
    expect(confirmed.confirmedAt).toMatch(/^\d{4}-/)
    expect((await refusal(demo.actions.confirmStatement(home.id, 'small-portions'))).code).toBe('not_early')
    expect((await refusal(demo.actions.confirmStatement(home.id, 'how-ordered'))).code).toBe('not_early')
  })

  it('removes a statement for everyone', async () => {
    const demo = demoAs('burak')
    await demo.actions.removeStatement(home.id, 'small-portions')
    demo.as('tom')
    expect(await find(demo, 'small-portions')).toBeUndefined()
  })
})

describe('adding a statement', () => {
  it('needs both languages, within the limit, and an early or open group', async () => {
    const demo = demoAs('burak')
    const count = (await demo.actions.loadSummary(home.id)).length
    const bad = [
      input({ text: { en: 'Only English', tr: '  ' } }),
      input({ text: { en: 'x'.repeat(1001), tr: 'y' } }),
      input({ group: undefined }),
      input({ group: 'confirmed' as never }),
    ]
    for (const one of bad) expect((await refusal(demo.actions.addStatement(home.id, one))).status).toBe(400)
    expect((await demo.actions.loadSummary(home.id)).length).toBe(count)
  })

  it('stores both texts, the source and the owners who said it, from the active conversation', async () => {
    const demo = demoAs('burak')
    const added = await demo.actions.addStatement(home.id, input({ source: 'onPaper', saidBy: ['elif', 'elif'] }))
    expect(added).toMatchObject({
      group: 'early',
      source: 'onPaper',
      conversationNumber: 1,
      version: 1,
      saidBy: [{ id: 'elif', name: 'Elif Yıldız', left: false }],
      text: input().text,
    })
  })

  it('names owners of this project only', async () => {
    const demo = demoAs('burak')
    for (const who of ['burak', 'assistant', 'nobody']) {
      expect((await refusal(demo.actions.addStatement(home.id, input({ saidBy: [who] })))).code).toBe('unknown_speaker')
    }
  })
})

describe('editing a statement', () => {
  it('keeps the original answer when an owner tries to change it from an old page', async () => {
    const demo = demoAs('tom')
    const id = 'small-portions'
    const seen = await demo.actions.reactToStatement(home.id, id, 1, 'right')
    demo.as('burak')
    const edited = await demo.actions.editStatement(home.id, id, input())
    demo.as('tom')
    for (const request of [
      demo.actions.reactToStatement(home.id, id, seen.version, 'notRight', 'A correction'),
      demo.actions.clearReaction(home.id, id, seen.version),
    ]) {
      expect(await refusal(request)).toMatchObject({ status: 409, code: 'statement_changed', key: 'summaryChanged' })
    }
    expect((await find(demo, id))?.reactions).toEqual(edited.reactions)
  })

  it('keeps the earlier words for the answers given to them', async () => {
    const demo = demoAs('burak')
    const before = await find(demo, 'neighbours-buy')
    const edited = await demo.actions.editStatement(
      home.id,
      'neighbours-buy',
      input({ text: { en: 'New words.', tr: 'Yeni sözler.' } }),
    )
    expect(edited.version).toBe(2)
    expect(edited.text).toEqual({ en: 'New words.', tr: 'Yeni sözler.' })
    expect(edited.reactions).toHaveLength(2)
    for (const reaction of edited.reactions) expect(reaction.earlierText).toEqual(before?.text)
  })

  it('gives an answer made after the edit the new words', async () => {
    const demo = demoAs('burak')
    await demo.actions.editStatement(home.id, 'small-portions', input({ text: { en: 'New.', tr: 'Yeni.' } }))
    demo.as('tom')
    const answered = await demo.actions.reactToStatement(home.id, 'small-portions', 2, 'right')
    expect(answered.reactions[0].earlierText).toBeNull()
  })

  it('does not make a new version when only the source or the kind changes', async () => {
    const demo = demoAs('burak')
    const same = (await find(demo, 'small-portions'))!
    const edited = await demo.actions.editStatement(home.id, 'small-portions', {
      text: same.text,
      group: 'open',
      source: 'inPerson',
    })
    expect(edited).toMatchObject({ version: 1, group: 'open', source: 'inPerson' })
  })

  it('moves an early interpretation to open and back, but never to confirmed', async () => {
    const demo = demoAs('burak')
    const same = (await find(demo, 'small-portions'))!
    const edit = (group: SummaryInput['group']) =>
      demo.actions.editStatement(home.id, 'small-portions', { text: same.text, group, source: same.source })
    expect((await edit('open')).group).toBe('open')
    expect((await edit('early')).group).toBe('early')
    expect((await refusal(edit('confirmed' as never))).status).toBe(400)
  })

  it('keeps a confirmed statement confirmed, and confirms new words as Burak’s', async () => {
    const demo = demoAs('burak')
    const confirmed = await demo.actions.confirmStatement(home.id, 'small-portions')
    const text = { en: 'A few portions at a time.', tr: 'Bir seferde birkaç porsiyon.' }
    const withGroup = demo.actions.editStatement(home.id, 'small-portions', { text, group: 'open', source: 'discussion' })
    expect((await refusal(withGroup)).code).toBe('cannot_change_group')
    const edited = await demo.actions.editStatement(home.id, 'small-portions', { text, source: 'discussion' })
    expect(edited).toMatchObject({ group: 'confirmed', version: 2, text, confirmedByName: 'Burak' })
    expect(edited.confirmedAt! >= confirmed.confirmedAt!).toBe(true)
  })

  it('lets someone who has left stay named, but names only current owners anew', async () => {
    const demo = demoAs('burak')
    const same = (await find(demo, 'cook-chooses'))!
    demo.leave('tom')
    const edit = (saidBy: string[]) =>
      demo.actions.editStatement(home.id, 'cook-chooses', { text: same.text, source: 'discussion', saidBy })
    expect((await edit(['tom'])).saidBy).toEqual([{ id: 'tom', name: 'Tom Bennett', left: true }])
    expect((await edit([])).saidBy).toEqual([])
    expect((await refusal(edit(['tom']))).code).toBe('unknown_speaker')
  })
})

describe('a queue proposal that rewords a statement', () => {
  it('is a new version, with the old words kept, and never confirmed', () => {
    let state = reducer(createInitialState(), { type: 'viewAs', id: 'burak' })
    const room = state.rooms[home.id]
    const before = room.statements.find((s) => s.id === 'small-portions')!
    state = {
      ...state,
      rooms: {
        ...state.rooms,
        [home.id]: {
          ...room,
          queue: [
            {
              id: 'p1',
              kind: 'statement',
              group: 'early',
              text: { en: 'Reworded.' },
              replaces: 'small-portions',
              messageIds: ['seed-5'],
            },
          ],
        },
      },
    }
    const after = reducer(state, { type: 'approve', roomId: home.id, itemId: 'p1', now: '2026-12-10T10:00:00.000Z' })
    const next = after.rooms[home.id].statements.find((s) => s.id === 'small-portions')!
    expect(next).toMatchObject({ group: 'early', version: 2, text: { en: 'Reworded.' } })
    expect(next.earlier[1]).toEqual(before.text)
    expect(next.confirmedBy).toBeUndefined()
  })
})
