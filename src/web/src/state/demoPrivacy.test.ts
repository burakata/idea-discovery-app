import { describe, expect, it } from 'vitest'
import { createConsultantActions, createInitialState, DEMO_PRIVACY_CONTACT } from './demoStore'

describe('the demo: the privacy contact', () => {
  it('answers with an invented sample, never a real name or address', async () => {
    const latest = { current: createInitialState() }
    const actions = createConsultantActions(latest, () => {}, () => undefined, 'https://demo.test', 'Test')

    const contact = await actions.privacyContact()

    expect(contact).toEqual(DEMO_PRIVACY_CONTACT)
    expect(contact.name).not.toBe('')
    expect(contact.email).toMatch(/@example\.test$/)
  })
})
