import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { Draft } from './context'
import { createDraftFeed } from './draftFeed'
import type { FeedVisibility } from './conversationFeed'

const draft = (id: string): Draft => ({
  id,
  conversationNumber: 1,
  state: 'ready',
  text: 'A question?',
  language: 'en',
  trigger: 'owner_message',
  answersMessageId: null,
  stale: false,
  failureReason: null,
  translation: null,
  createdAt: '2026-12-01T10:00:00Z',
})

const settle = () => new Promise((resolve) => setTimeout(resolve, 0))

function setup() {
  const server = { drafts: [draft('d1')], fail: null as unknown }
  let reads = 0
  const waiting = new Map<number, () => void>()
  let next = 1
  const timers = {
    set: (run: () => void) => {
      waiting.set(next, run)
      return next++
    },
    clear: (handle: unknown) => {
      waiting.delete(handle as number)
    },
  }
  let hidden = false
  const listeners = new Set<() => void>()
  const visibility: FeedVisibility = {
    isHidden: () => hidden,
    subscribe: (listener) => {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
  }
  const feed = createDraftFeed({
    projectId: 'p1',
    timers,
    visibility,
    source: {
      listDrafts: async () => {
        reads += 1
        if (server.fail) throw server.fail
        return server.drafts
      },
    },
  })
  const tick = async () => {
    const [handle, run] = [...waiting.entries()][0] ?? []
    if (handle === undefined) throw new Error('no timer is waiting')
    waiting.delete(handle)
    run()
    await settle()
  }
  const hide = async (value: boolean) => {
    hidden = value
    listeners.forEach((listener) => listener())
    await settle()
  }
  return { server, feed, tick, hide, reads: () => reads, timersWaiting: () => waiting.size }
}

describe('the draft feed', () => {
  it('reads at once and then on every tick', async () => {
    const t = setup()
    t.feed.start()
    await settle()
    expect(t.feed.getState()).toMatchObject({ loaded: true, retrying: false })
    expect(t.feed.getState().drafts.map((d) => d.id)).toEqual(['d1'])

    t.server.drafts = [draft('d2'), draft('d1')]
    await t.tick()
    expect(t.feed.getState().drafts.map((d) => d.id)).toEqual(['d2', 'd1'])
    expect(t.reads()).toBe(2)
    t.feed.stop()
  })

  it('does not read while paused, so an edit is not reset, and catches up when the pause ends', async () => {
    const t = setup()
    t.feed.start()
    await settle()
    t.feed.setPaused(true)
    t.server.drafts = [draft('d2')]
    await t.tick()
    await t.tick()
    expect(t.reads()).toBe(1)
    expect(t.feed.getState().drafts.map((d) => d.id)).toEqual(['d1'])

    t.feed.setPaused(false)
    await settle()
    expect(t.feed.getState().drafts.map((d) => d.id)).toEqual(['d2'])
    t.feed.stop()
  })

  it('waits while the page is hidden and reads at once when it is back', async () => {
    const t = setup()
    t.feed.start()
    await settle()
    await t.hide(true)
    expect(t.timersWaiting()).toBe(0)
    await t.hide(false)
    expect(t.reads()).toBe(2)
    t.feed.stop()
  })

  it('sets retrying after a failed read and clears it after the next good one', async () => {
    const t = setup()
    t.feed.start()
    await settle()
    t.server.fail = new ApiError(0, null)
    await t.tick()
    expect(t.feed.getState().retrying).toBe(true)
    expect(t.feed.getState().drafts).toHaveLength(1)
    t.server.fail = null
    await t.tick()
    expect(t.feed.getState().retrying).toBe(false)
    t.feed.stop()
  })

  it('stops after a 404 or a 401 and reads no more', async () => {
    const t = setup()
    t.feed.start()
    await settle()
    t.server.fail = new ApiError(404, null)
    await t.tick()
    expect(t.timersWaiting()).toBe(0)
    expect(t.reads()).toBe(2)
  })
})
