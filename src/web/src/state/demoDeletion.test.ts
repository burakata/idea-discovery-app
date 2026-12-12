import { describe, expect, it } from 'vitest'
import { projects } from '../projects'
import { createInitialState, reducer } from './demoStore'
import * as demo from './demoPeople'
import type { AppState } from './types'

const home = projects[0].id

// The first sample owner who has written in the sample discussion.
function writer(state: AppState) {
  const messages = state.rooms[home].conversations[0].messages
  const id = messages.find((message) => state.people[message.authorId].role === 'owner')!.authorId
  return { id, name: state.people[id].name }
}

const wroteIn = (state: AppState, id: string) =>
  state.rooms[home].conversations[0].messages.filter((message) => message.authorId === id).length

describe('the demo: deleting', () => {
  it('keeps a deleted person’s messages with no name, and takes their access', () => {
    const before = createInitialState()
    const { id, name } = writer(before)
    const state = demo.deletePerson(before, id, name, false)
    expect(wroteIn(state, id)).toBe(wroteIn(before, id))
    expect(state.people[id]).toMatchObject({ name: '', deleted: true, roomId: null })
    expect(demo.detailsOf(state, home).members.map((member) => member.userId)).not.toContain(id)
    expect(state.sessions[id]).toBeUndefined()
  })

  it('deletes their messages too when asked', () => {
    const before = createInitialState()
    const { id, name } = writer(before)
    expect(wroteIn(demo.deletePerson(before, id, name, true), id)).toBe(0)
  })

  it('refuses a wrong name and Burak himself', () => {
    const state = createInitialState()
    expect(() => demo.deletePerson(state, writer(state).id, 'someone else', false)).toThrow()
    expect(() => demo.deletePerson(state, 'burak', state.people.burak.name, false)).toThrow()
    expect(() => demo.deleteProject(state, home, '')).toThrow()
  })

  it('removes a sample project for good, in the reducer too', () => {
    const before = createInitialState()
    const title = demo.textsOf(before, home)!.title.tr
    const state = reducer(before, { type: 'deleteProject', projectId: home, confirmName: title })
    expect(demo.projectIds(state)).not.toContain(home)
    expect(state.rooms[home]).toBeUndefined()
    expect(() => demo.detailsOf(state, home)).toThrow()
  })
})
