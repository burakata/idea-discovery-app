import { afterEach, describe, expect, it, vi } from 'vitest'
import { PUBLISHED_REFRESH_MS, watchPublished } from './publishedRefresh'

function setup(delay: () => number | null = () => null, live = true) {
  vi.useFakeTimers()
  const events = new EventTarget()
  let hidden = false
  const read = vi.fn(async () => {})
  const stop = watchPublished(read, delay, live, {
    isHidden: () => hidden,
    subscribe: (listener) => {
      events.addEventListener('visibilitychange', listener)
      return () => events.removeEventListener('visibilitychange', listener)
    },
  }, events)
  return {
    read, stop,
    focus: () => events.dispatchEvent(new Event('focus')),
    hide(value: boolean) {
      hidden = value
      events.dispatchEvent(new Event('visibilitychange'))
    },
  }
}

afterEach(() => { vi.useRealTimers() })

describe('published idea and summary updates', () => {
  it('checks even with no corrections, waits when hidden and catches up once on return', async () => {
    const page = setup()
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS)
    expect(page.read).toHaveBeenCalledTimes(1)
    page.hide(true)
    page.focus()
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS * 2)
    expect(page.read).toHaveBeenCalledTimes(1)
    page.hide(false)
    page.focus()
    await vi.advanceTimersByTimeAsync(0)
    expect(page.read).toHaveBeenCalledTimes(2)
    page.focus()
    await vi.advanceTimersByTimeAsync(0)
    expect(page.read).toHaveBeenCalledTimes(3)
    page.stop()
    page.focus()
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS)
    expect(page.read).toHaveBeenCalledTimes(3)
  })

  it('never overlaps a slow read or starts another after the editor opens', async () => {
    const { read, focus, stop } = setup()
    let finish!: () => void
    read.mockImplementationOnce(() => new Promise<void>((resolve) => { finish = resolve }))
    focus()
    await vi.advanceTimersByTimeAsync(0)
    focus()
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS * 2)
    expect(read).toHaveBeenCalledTimes(1)
    stop()
    finish()
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS)
    expect(read).toHaveBeenCalledTimes(1)
  })

  it.each([true, false])('keeps bounded translation checks with live updates %s', async (live) => {
    let delay: number | null = 5_000
    const { read, stop } = setup(() => delay, live)
    delay = 10_000
    await vi.advanceTimersByTimeAsync(5_000)
    expect(read).toHaveBeenCalledTimes(1)
    delay = null
    await vi.advanceTimersByTimeAsync(10_000)
    expect(read).toHaveBeenCalledTimes(2)
    await vi.advanceTimersByTimeAsync(PUBLISHED_REFRESH_MS)
    expect(read).toHaveBeenCalledTimes(live ? 3 : 2)
    stop()
  })
})
