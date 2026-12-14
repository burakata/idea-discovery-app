import { useEffect, useRef, useState } from 'react'

// What a button that opens a small panel needs: it closes on Escape and on a press outside.
// The menu's button is the first one inside `root`; Escape gives the keyboard focus back to it,
// a press outside leaves it where it went.
export function useMenu() {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const focusButton = () => root.current?.querySelector('button')?.focus()

  useEffect(() => {
    if (!open) return
    const outside = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false)
    }
    const escape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return
      setOpen(false)
      focusButton()
    }
    document.addEventListener('pointerdown', outside)
    document.addEventListener('keydown', escape)
    return () => {
      document.removeEventListener('pointerdown', outside)
      document.removeEventListener('keydown', escape)
    }
  }, [open])

  return { open, setOpen, root, focusButton }
}
