// When the discussion's thread scrolls by itself, as plain code so it can be tested: it follows
// a reader who is at the bottom, and never moves one who is reading further up.

// This close to the bottom still counts as being there.
export const NEAR_BOTTOM = 80

export interface ScrollBox {
  scrollTop: number
  scrollHeight: number
  clientHeight: number
}

export const isNearBottom = (box: ScrollBox): boolean =>
  box.scrollHeight - box.scrollTop - box.clientHeight <= NEAR_BOTTOM

// What a change in the messages does. `following` holds on first load and a switch of
// conversation, at the bottom, and after sending from this screen.
export function threadMove(following: boolean, added: boolean): 'bottom' | 'offer' | 'stay' {
  if (following) return 'bottom'
  return added ? 'offer' : 'stay'
}

// Where a following thread goes when its height changes (keyboard, the composer growing): the
// bottom, but not so far that the chosen answer option leaves the top. `chosenTop` is that
// option's distance below the thread's top edge, or null with none chosen.
export function scrollAfterResize(box: ScrollBox, chosenTop: number | null): number {
  const bottom = box.scrollHeight - box.clientHeight
  return chosenTop !== null && chosenTop >= 0 ? Math.min(bottom, box.scrollTop + chosenTop) : bottom
}
