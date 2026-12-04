import { describe, expect, it } from 'vitest'
import { cameFromWithinApp, FIRST_PAGE_KEY } from './privacyBack'

describe('the privacy notice: where "Back" goes', () => {
  it('stays on the home page when the notice was the first page opened', () => {
    expect(cameFromWithinApp(FIRST_PAGE_KEY)).toBe(false)
    expect(cameFromWithinApp('default')).toBe(false)
  })

  it('goes back in history when the person arrived from another page of the app', () => {
    expect(cameFromWithinApp('k3j9x2ab')).toBe(true)
  })
})
