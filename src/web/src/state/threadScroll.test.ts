import { describe, expect, it } from 'vitest'
import { isNearBottom, NEAR_BOTTOM, scrollAfterResize, threadMove } from './threadScroll'

const box = (scrollTop: number) => ({ scrollTop, scrollHeight: 1000, clientHeight: 400 })

describe('the thread while it is being read', () => {
  it('counts the reader as at the bottom only close to it', () => {
    expect(isNearBottom(box(600))).toBe(true)
    expect(isNearBottom(box(600 - NEAR_BOTTOM))).toBe(true)
    expect(isNearBottom(box(600 - NEAR_BOTTOM - 1))).toBe(false)
  })

  it('follows a reader at the bottom, and only offers new messages to one further up', () => {
    expect(threadMove(true, true)).toBe('bottom')
    expect(threadMove(false, true)).toBe('offer')
    expect(threadMove(false, false)).toBe('stay')
  })

  it('stays at the bottom when it shrinks, without pushing the chosen option off the top', () => {
    expect(scrollAfterResize(box(500), null)).toBe(600)
    expect(scrollAfterResize(box(500), 40)).toBe(540)
    expect(scrollAfterResize(box(500), 300)).toBe(600)
    // Already above the top when the height changed: nothing to keep in view.
    expect(scrollAfterResize(box(500), -20)).toBe(600)
  })
})
