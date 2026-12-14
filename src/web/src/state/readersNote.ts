// Whether this person has seen, on this device, the line saying who reads their messages.
// Storage may be unavailable: then it shows again.
const PREFIX = 'idea-discovery-rooms-readers-note:'

export function readersNoteSeen(userId: string): boolean {
  try {
    return window.localStorage.getItem(PREFIX + userId) !== null
  } catch {
    return false
  }
}

export function markReadersNoteSeen(userId: string): void {
  try {
    window.localStorage.setItem(PREFIX + userId, 'seen')
  } catch {
    // Not remembering it is all that happens.
  }
}
