import { useEffect, useRef, useState } from 'react'
import { Button } from './Button'
import styles from './ActionMenu.module.css'

export interface ActionItem {
  label: string
  onSelect: () => void
  disabled?: boolean
  // A lighter line under the label, such as why the action is not available.
  hint?: string
}

// One button that opens a short list of actions, so a row of them takes the room of one.
// Closes after a choice, on Escape and on a press outside. After a choice and on Escape the
// keyboard focus goes back to the menu's button; a press outside leaves it where it went.
export function ActionMenu({ label, items }: { label: string; items: ActionItem[] }) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  // The menu's button is the first one inside.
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

  return (
    <div className={styles.root} ref={root}>
      <Button size="sm" iconRight="chevron" aria-haspopup="true" aria-expanded={open} onClick={() => setOpen(!open)}>
        {label}
      </Button>
      {open && (
        <ul className={styles.menu}>
          {items.map((item) => (
            <li key={item.label}>
              <button
                type="button"
                className={styles.item}
                disabled={item.disabled}
                onClick={() => {
                  setOpen(false)
                  // Before the action, so a dialog it opens can give focus back to the button.
                  focusButton()
                  item.onSelect()
                }}
              >
                {item.label}
                {item.hint && <span className={styles.hint}>{item.hint}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
