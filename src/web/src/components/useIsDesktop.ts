import { useSyncExternalStore } from 'react'

// The width where the shell shows its desktop layout.
const desktop = window.matchMedia('(min-width: 900px)')

export function useIsDesktop(): boolean {
  return useSyncExternalStore(
    (listener) => {
      desktop.addEventListener('change', listener)
      return () => desktop.removeEventListener('change', listener)
    },
    () => desktop.matches,
  )
}
