import { describe, expect, it } from 'vitest'
import { ApiError, createApiClient } from './client'
import { createPrivacyApi, toPrivacyContact } from './privacy'

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

function setup(answer: Response) {
  const urls: string[] = []
  const effects: string[] = []
  const send = (async (input: RequestInfo | URL) => {
    urls.push(String(input))
    return answer
  }) as typeof fetch
  const api = createApiClient({ fetch: send, onStatus: (effect) => effects.push(effect) })
  return { privacy: createPrivacyApi(api), urls, effects }
}

describe('the privacy contact', () => {
  it('is read from /api/privacy/contact and trimmed', async () => {
    const { privacy, urls } = setup(json({ name: ' Ada Controller ', email: 'privacy@rooms.test' }))
    expect(await privacy.contact()).toEqual({ name: 'Ada Controller', email: 'privacy@rooms.test' })
    expect(urls).toEqual(['/api/privacy/contact'])
  })

  it('reads anything that is not text as missing', () => {
    expect(toPrivacyContact({ name: 4, email: null })).toEqual({ name: '', email: '' })
    expect(toPrivacyContact(undefined)).toEqual({ name: '', email: '' })
  })

  it('throws when the server cannot answer, and a 404 does not send the person to a list', async () => {
    const { privacy, effects } = setup(json({}, 404))
    await expect(privacy.contact()).rejects.toBeInstanceOf(ApiError)
    expect(effects).toEqual([])
  })
})
