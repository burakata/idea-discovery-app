// Unsent discussion replies stay on this device across reloads and expired sessions.
// One entry per person holds a draft for each project and conversation.
import type { ConversationSummary } from './context'

const PREFIX = 'idea-discovery-rooms-unsent:'

type Reading = Pick<Storage, 'getItem'>
type Writing = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>

export interface Place {
  userId: string
  projectId: string
  number: number
}

export interface AnswerChoice {
  messageId: string
  optionId: string
}

export interface UnsentDraft {
  text: string
  choice: AnswerChoice | null
}

const slot = (place: Place) => `${place.projectId}/${place.number}`

// Plain text stays in its original format. A note is never read without its choice.
type Stored = string | { text: string; choice: AnswerChoice }

function readAll(userId: string, storage: Reading): Record<string, Stored> {
  const raw = storage.getItem(PREFIX + userId)
  const drafts: Record<string, Stored> = Object.create(null)
  let stored: unknown
  try {
    stored = JSON.parse(raw ?? 'null')
  } catch {
    // Allow the next save to replace unreadable data.
    return drafts
  }
  if (!stored || typeof stored !== 'object' || Array.isArray(stored)) return drafts
  for (const [key, value] of Object.entries(stored)) {
    if (typeof value === 'string') {
      drafts[key] = value
    } else if (typeof value?.text === 'string') {
      const { messageId, optionId } = value.choice ?? {}
      if (typeof messageId === 'string' && messageId.trim() && typeof optionId === 'string' && optionId.trim()) {
        drafts[key] = { text: value.text, choice: { messageId, optionId } }
      }
    }
  }
  return drafts
}

export function readDraft(place: Place, storage?: Reading): UnsentDraft {
  try {
    const saved = readAll(place.userId, storage ?? window.localStorage)[slot(place)] ?? ''
    return typeof saved === 'string' ? { text: saved, choice: null } : saved
  } catch {
    return { text: '', choice: null }
  }
}

type Conversations = Pick<ConversationSummary, 'number' | 'state'>[]

function newestFinishedDraft(
  shown: Place,
  conversations: Conversations,
  kind: 'plain' | 'any',
  storage?: Reading,
): { number: number; draft: Stored } | null {
  if (!conversations.some((c) => c.number === shown.number && c.state === 'active')) return null
  let drafts
  try {
    drafts = readAll(shown.userId, storage ?? window.localStorage)
  } catch {
    return null
  }
  for (const { number, state } of [...conversations].sort((a, b) => b.number - a.number)) {
    if (state !== 'finished') continue
    const draft = drafts[slot({ ...shown, number })]
    if (draft && (kind === 'any' || typeof draft === 'string')) return { number, draft }
  }
  return null
}

// Carry only the newest plain text. An answer and its note stay with their question.
export function leftBehind(shown: Place, conversations: Conversations, storage?: Reading) {
  const saved = newestFinishedDraft(shown, conversations, 'plain', storage)
  return typeof saved?.draft === 'string' ? { number: saved.number, text: saved.draft } : null
}

// Point back to an answer only when it is the newest finished draft of either kind.
export function answerLeftBehind(shown: Place, conversations: Conversations, storage?: Reading) {
  const saved = newestFinishedDraft(shown, conversations, 'any', storage)
  return saved && typeof saved.draft !== 'string' ? saved.number : null
}

// A choice alone is a complete draft. Store only its identifiers and resolve the label in the thread.
export function saveDraft(place: Place, { text, choice }: UnsentDraft, storage?: Writing): boolean {
  try {
    const target = storage ?? window.localStorage
    const all = readAll(place.userId, target)
    if (choice) all[slot(place)] = { text, choice: { messageId: choice.messageId, optionId: choice.optionId } }
    else if (text.trim()) all[slot(place)] = text
    else delete all[slot(place)]
    if (Object.keys(all).length > 0) target.setItem(PREFIX + place.userId, JSON.stringify(all))
    else target.removeItem(PREFIX + place.userId)
    return true
  } catch {
    // Continue with the in-memory draft when storage is unavailable.
    return false
  }
}

export function sameDraft(a: UnsentDraft, b: UnsentDraft): boolean {
  return a.text.trim() === b.text.trim()
    && a.choice?.messageId === b.choice?.messageId
    && a.choice?.optionId === b.choice?.optionId
}

// A send may finish while the writer edits the same box or moves to another conversation.
export function stillSentDraft(
  current: number | null, draft: UnsentDraft, to: number, from: number | null, sent: UnsentDraft,
): boolean {
  return (current === to || current === from) && sameDraft(draft, sent)
}

// After sending: only the draft that was sent goes, never something chosen or typed since.
export function forgetDraft(place: Place, sent: UnsentDraft, storage?: Writing): void {
  if (sameDraft(readDraft(place, storage), sent)) saveDraft(place, { text: '', choice: null }, storage)
}

// A deliberate sign-out clears all this person's drafts.
export function forgetUnsent(userId: string, storage?: Partial<Pick<Storage, 'removeItem'>>): void {
  try {
    const target = storage ?? window.localStorage
    target.removeItem?.(PREFIX + userId)
  } catch {
    // Nothing could have been kept either.
  }
}
