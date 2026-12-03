// The privacy notice's contact: who is responsible and how to reach them. The server
// reads both from its settings. Data is checked where it comes in (docs/engineering.md
// section 7): anything that is not text is read as missing.
import type { PrivacyContact } from '../state/context'
import type { ApiClient } from './client'

type Row = Record<string, unknown>

const str = (value: unknown): string => (typeof value === 'string' ? value.trim() : '')

export function toPrivacyContact(body: Row | undefined): PrivacyContact {
  return { name: str(body?.name), email: str(body?.email) }
}

export function createPrivacyApi(api: ApiClient) {
  return {
    // Open to anyone, signed in or not. A 404 here is never "the project is gone".
    async contact(): Promise<PrivacyContact> {
      return toPrivacyContact(await api.get<Row>('/privacy/contact', { expectMissing: true }))
    },
  }
}
