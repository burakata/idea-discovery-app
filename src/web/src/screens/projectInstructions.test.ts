import { describe, expect, it } from 'vitest'
import { apiField, createConsultantApi, toApiProject, toProject } from '../api/consultant'
import { ApiError, createApiClient } from '../api/client'
import { LANGS } from '../languages'
import { projects } from '../projects'
import { createInitialState, reducer } from '../state/demoStore'
import * as demo from '../state/demoPeople'
import { cleanDraft, emptyDraft, INSTRUCTIONS_LIMIT, validateDraft } from './projectFormRules'

const draft = { title: { en: 'New idea', tr: 'Yeni fikir' }, intro: { en: 'Intro', tr: 'Giriş' } }
const home = projects.find((project) => project.id === 'home-meals')!

describe('the instructions on the project form', () => {
  it('limits each language to the API limit, counted after trimming, and allows none', () => {
    const filled = emptyDraft()
    for (const lang of LANGS) {
      filled.title[lang] = 't'
      filled.intro[lang] = 'i'
    }
    expect(validateDraft(filled)).toEqual({})
    filled.instructions!.en = ' '.repeat(10) + 'x'.repeat(INSTRUCTIONS_LIMIT)
    expect(validateDraft(filled)).toEqual({})
    filled.instructions!.tr = 'x'.repeat(INSTRUCTIONS_LIMIT + 1)
    expect(validateDraft(filled)).toEqual({ 'instructions.tr': 'instructionsTooLong' })
    expect(INSTRUCTIONS_LIMIT).toBe(4000)
    expect(cleanDraft({ ...filled, instructions: { en: '  hi  ', tr: '' } }).instructions).toEqual({ en: 'hi', tr: '' })
  })
})

describe('the instructions in the API shapes', () => {
  it('sends them by language, and leaves them out when the draft has none', () => {
    const body = toApiProject({ ...draft, instructions: { en: 'Be brief', tr: 'Kısa ol' } })
    expect(body[apiField('instructions', 'en')]).toBe('Be brief')
    expect(body[apiField('instructions', 'tr')]).toBe('Kısa ol')
    expect(Object.keys(toApiProject(draft)).some((key) => key.startsWith('instructions'))).toBe(false)
  })

  it('reads the API instructions keyed by language, and none as empty text', () => {
    const read = toProject({ id: 'p1', instructions: { en: 'Be brief', tr: 'Kısa ol', version: 3 } })
    expect(read.instructions).toEqual({ en: 'Be brief', tr: 'Kısa ol' })
    expect(toProject({ id: 'p1' }).instructions).toEqual({ en: '', tr: '' })
    expect(toProject({ id: 'p1', instructions: { en: 5, tr: null, version: null } }).instructions).toEqual({ en: '', tr: '' })
  })

  it('saves them in the PUT body and reads them back from the project', async () => {
    const calls: Array<{ method: string; body?: unknown }> = []
    const send = (async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === '/api/auth/csrf') return new Response(JSON.stringify({ token: 'T' }), { status: 200 })
      calls.push({ method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : undefined })
      return new Response(JSON.stringify({ id: 'p1', instructions: { en: 'Be brief', tr: '', version: 1 } }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      })
    }) as typeof fetch
    const consultant = createConsultantApi(createApiClient({ fetch: send, onStatus: () => {} }))
    const saved = await consultant.saveProject('p1', { ...draft, instructions: { en: 'Be brief', tr: '' } })
    expect(calls[0].method).toBe('PUT')
    expect(calls[0].body).toMatchObject({ instructionsEn: 'Be brief', instructionsTr: '' })
    expect(saved.instructions.en).toBe('Be brief')
  })
})

describe('the demo keeps the instructions per project', () => {
  it('gives the home-meals sample its own, in both languages, and no other sample any', () => {
    const state = createInitialState()
    const sample = demo.detailsOf(state, home.id).instructions
    expect(sample).toEqual(home.aiInstructions)
    for (const lang of LANGS) expect(sample[lang].length).toBeGreaterThan(0)
    for (const other of projects.filter((project) => project.id !== home.id))
      expect(demo.detailsOf(state, other.id).instructions).toEqual({ en: '', tr: '' })
  })

  it('stores what Burak saves for one project and leaves the others alone', () => {
    let state = createInitialState()
    const id = demo.newProjectId(state)
    state = reducer(state, { type: 'createProject', id, draft: { ...draft, instructions: { en: 'Mine', tr: 'Benim' } } })
    expect(demo.detailsOf(state, id).instructions).toEqual({ en: 'Mine', tr: 'Benim' })
    state = reducer(state, { type: 'saveProject', id: home.id, draft: { ...draft, instructions: { en: 'Changed', tr: '' } } })
    expect(demo.detailsOf(state, home.id).instructions).toEqual({ en: 'Changed', tr: '' })
    expect(demo.detailsOf(state, id).instructions).toEqual({ en: 'Mine', tr: 'Benim' })
  })

  it('lets Burak clear a sample project’s instructions, and a save without the field keeps them', () => {
    let state = createInitialState()
    state = reducer(state, { type: 'saveProject', id: home.id, draft })
    expect(demo.detailsOf(state, home.id).instructions).toEqual(home.aiInstructions)
    state = reducer(state, { type: 'saveProject', id: home.id, draft: { ...draft, instructions: { en: '', tr: '' } } })
    expect(demo.detailsOf(state, home.id).instructions).toEqual({ en: '', tr: '' })
  })

  it('keeps a created project’s instructions when a later save leaves the field out', () => {
    let state = createInitialState()
    const id = demo.newProjectId(state)
    state = reducer(state, { type: 'createProject', id, draft: { ...draft, instructions: { en: 'Mine', tr: 'Benim' } } })
    state = reducer(state, { type: 'saveProject', id, draft: { ...draft, title: { en: 'Renamed', tr: 'Yeni ad' } } })
    expect(demo.detailsOf(state, id).title.en).toBe('Renamed')
    expect(demo.detailsOf(state, id).instructions).toEqual({ en: 'Mine', tr: 'Benim' })
  })

  it('still reports a gone project as gone', () => {
    expect(() => demo.detailsOf(createInitialState(), 'nope')).toThrow(ApiError)
  })
})
