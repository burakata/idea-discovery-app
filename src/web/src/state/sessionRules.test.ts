import { describe, expect, it } from 'vitest'
import { landingRoom, languageToSave, projectDestination, validSignInEmail } from './sessionRules'

describe('returning to an authorised room', () => {
  const project = { id: 'fe57dffd-12de-47a8-8cc7-a1a7b9987c7d', title: { en: 'Shop' } }
  const second = { ...project, id: 'ae57dffd-12de-47a8-8cc7-a1a7b9987c7d' }
  const path = '/projects/' + project.id
  it.each(['', '/discussion', '/discussion?c=11', '/summary'])('restores the project section %s for members alone', (section) => {
    for (const consultant of [true, false]) {
      expect(landingRoom(consultant, [project, second], path + section)).toBe(path + section)
      expect(landingRoom(consultant, [], path + section)).toBeNull()
    }
    expect(landingRoom(false, [second], path + section)).toBe('/projects/' + second.id)
  })

  it('opens one project directly for owners and otherwise keeps the list', () => {
    expect(landingRoom(false, [project], null)).toBe(path)
    expect(landingRoom(true, [project], null)).toBeNull()
    expect(landingRoom(false, [project, second], null)).toBeNull()
    expect(landingRoom(false, [], null)).toBeNull()
  })

  it('allows sample and locally created project addresses only in the demo and only for members', () => {
    for (const id of ['home-meals', 'new-42']) {
      const target = '/projects/' + id + '/discussion?c=2'
      expect(landingRoom(true, [{ ...project, id }], target)).toBe(__DEMO__ ? target : null)
      expect(landingRoom(true, [project], target)).toBeNull()
    }
    expect(projectDestination('/projects/not-a-sample')).toBeUndefined()
  })

  it.each([
    'https://example.com', '//example.com', '/sign-in#t=a', '/projects/new', '/projects/test',
    path + '/edit', path + '/queue', path + '/print', path + '/summary?c=2', path + '/discussion?c=0',
    path + '/discussion?c=1&x=2', path + '/discussion?c=2147483648', path + '/discussion?c=-1',
    path + '/discussion?c=2#x', path + '/../../join', path + '%2Fsummary', path + '\\evil',
  ])('never forwards %s', (input) => expect(projectDestination(input)).toBeUndefined())
})

describe('email validation', () => {
  it.each(['', 'a@', 'x@y', 'a@@b.test', 'a.b.test', 'a@b..test', 'a @b.test', 'a'.repeat(250) + '@b.test'])(
    'flags %s before sending', address => expect(validSignInEmail(address)).toBe(false),
  )
  it('accepts plus addresses', () => expect(validSignInEmail('ada+test@b.example')).toBe(true))
})

describe('the language chosen before signing in', () => {
  it('is saved when it differs from the account', () => {
    expect(languageToSave('tr', 'en')).toBe('tr')
    expect(languageToSave('en', 'tr')).toBe('en')
  })

  it('leaves the account alone when the person did not touch the switch', () => {
    expect(languageToSave(null, 'tr')).toBeNull()
    expect(languageToSave(null, 'en')).toBeNull()
  })

  it('does not save what the account already has', () => {
    expect(languageToSave('tr', 'tr')).toBeNull()
  })
})
