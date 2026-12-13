// Text typed in the discussion's message box and not yet sent, kept on this device so an ended
// session or a reload does not lose it. One entry per person, holding one text per project and
// conversation, so nobody is shown another's. Storage may be unavailable: then nothing is kept.
import type { ConversationSummary } from './context'

const PREFIX = 'idea-discovery-rooms-unsent:'

type Reading = Pick<Storage, 'getItem'>
type Writing = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>

export interface Place {
  userId: string
  projectId: string
  number: number
}

const slot = (place: Place) => `${place.projectId}/${place.number}`

// What is read back is checked: only an object's text values are taken.
function readAll(userId: string, storage: Reading): Record<string, string> {
  try {
    const stored: unknown = JSON.parse(storage.getItem(PREFIX + userId) ?? 'null')
    if (typeof stored !== 'object' || stored === null || Array.isArray(stored)) return {}
    return Object.fromEntries(Object.entries(stored).filter((entry): entry is [string, string] => typeof entry[1] === 'string'))
  } catch {
    return {}
  }
}

export function readUnsent(place: Place, storage?: Reading): string {
  try {
    return readAll(place.userId, storage ?? window.localStorage)[slot(place)] ?? ''
  } catch {
    return ''
  }
}

// Text left in a conversation that was finished while its writer was away, for the active one
// being shown: the newest finished conversation that has any.
export function leftBehind(
  shown: Place,
  conversations: Pick<ConversationSummary, 'number' | 'state'>[],
  storage?: Reading,
): { number: number; text: string } | null {
  if (!conversations.some((c) => c.number === shown.number && c.state === 'active')) return null
  for (const { number, state } of [...conversations].sort((a, b) => b.number - a.number)) {
    const text = state === 'finished' ? readUnsent({ ...shown, number }, storage) : ''
    if (text) return { number, text }
  }
  return null
}

// An emptied box removes the text.
export function saveUnsent(place: Place, text: string, storage?: Writing): void {
  try {
    const target = storage ?? window.localStorage
    const all = readAll(place.userId, target)
    if (text.trim()) all[slot(place)] = text
    else delete all[slot(place)]
    if (Object.keys(all).length > 0) target.setItem(PREFIX + place.userId, JSON.stringify(all))
    else target.removeItem(PREFIX + place.userId)
  } catch {
    // Not keeping the text is all that happens.
  }
}

// A send may finish while the writer edits the same box or moves to another conversation.
export function stillSentDraft(
  current: number | null, typed: string, to: number, from: number | null, sent: string,
): boolean {
  return (current === to || current === from) && typed.trim() === sent
}

// After sending: only the text that was sent goes, never something typed since.
export function forgetSent(place: Place, sent: string, storage?: Writing): void {
  if (readUnsent(place, storage).trim() === sent) saveUnsent(place, '', storage)
}

// A deliberate sign-out: everything this person typed and did not send.
export function forgetUnsent(userId: string, storage?: Partial<Pick<Storage, 'removeItem'>>): void {
  try {
    const target = storage ?? window.localStorage
    target.removeItem?.(PREFIX + userId)
  } catch {
    // Nothing could have been kept either.
  }
}
