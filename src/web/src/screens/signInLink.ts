// The sign-in link carries its one-time token in the address fragment
// (/sign-in#t=<token>), which the browser never sends to a server. The page takes
// the token out and clears the fragment at once, so it does not stay in the
// address bar, the history or a copied address. The token is used only when the
// person presses "Sign in"; it is kept in memory until then and never stored.
import { projectDestination } from '../state/sessionRules'

let pending: string | null = null
let destination: string | undefined

export function signInDestination() {
  return destination
}

interface Where {
  hash: string
  pathname: string
  search: string
}

interface Replaceable {
  state: unknown
  replaceState: (state: unknown, unused: string, url: string) => void
}

export function takeSignInToken(
  location: Where = window.location,
  history: Replaceable = window.history,
): string | null {
  // Whatever the fragment held, it goes. Reading it again after this finds nothing,
  // so the token stays in `pending` for a second render of the same page.
  if (location.hash) {
    const params = new URLSearchParams(location.hash.replace(/^#/, ''))
    history.replaceState(history.state, '', location.pathname + location.search)
    pending = params.get('t') || null
    destination = projectDestination(params.get('next'))
  }
  return pending
}

export function forgetSignInToken(): void {
  pending = null
  destination = undefined
}

// Called once when the page loads, before anything is drawn, so the token leaves the
// address even if the session check is slow. Only the sign-in page's address is touched.
// `base` is the app's base path ('' or '/idea-discovery-app').
export function startupSignInToken(
  base: string,
  location: Where = window.location,
  history: Replaceable = window.history,
): void {
  const path = location.pathname.startsWith(base) ? location.pathname.slice(base.length) : location.pathname
  if (path === '/sign-in' || path === '/sign-in/') takeSignInToken(location, history)
}
