import { browserVisibility, type FeedVisibility } from '../state/conversationFeed'

// The whole summary is read, so check less often than the discussion. A pending
// translation can request a shorter delay. A hidden tab never starts a read.
export const PUBLISHED_REFRESH_MS = 30_000

export function watchPublished(
  read: () => Promise<void>,
  delay: () => number | null,
  live: boolean,
  visibility: FeedVisibility = browserVisibility,
  events: EventTarget = window,
) {
  let stopped = false
  let reading = false
  let timer: ReturnType<typeof setTimeout>

  const schedule = (returning = false) => {
    clearTimeout(timer)
    if (stopped || reading || visibility.isHidden()) return
    const wait = delay()
    if (wait === null && !live) return
    timer = setTimeout(async () => {
      if (stopped || visibility.isHidden()) return
      reading = true
      try {
        await read()
      } finally {
        reading = false
        schedule()
      }
    }, returning && live ? 0 : wait ?? PUBLISHED_REFRESH_MS)
  }

  const resume = () => schedule(true)
  const unsubscribe = visibility.subscribe(resume)
  if (live) events.addEventListener('focus', resume)
  schedule()
  return () => {
    stopped = true
    clearTimeout(timer)
    unsubscribe()
    events.removeEventListener('focus', resume)
  }
}
