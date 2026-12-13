import type { Lang } from '../languages'
import { findProject } from '../projects'
import type { ProjectCard } from './context'
import { roomPath } from './roomRules'

// Keep the sign-in destination a project route, never a general redirect URL.
export function projectDestination(input: unknown): string | undefined {
  if (typeof input !== 'string' || input.length > 80) return
  const match = /^\/projects\/([a-zA-Z0-9-]+)(?:\/summary|\/discussion(?:\?c=([1-9][0-9]*))?)?$/.exec(input)
  if (!match || (match[2] && Number(match[2]) > 2147483647)) return
  const id = match[1]
  if (/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(id)) return input.toLowerCase()
  if (__DEMO__ && (findProject(id) || /^new-\d+$/.test(id))) return input
}

export function landingRoom(consultant: boolean, projects: ProjectCard[], requested: unknown) {
  const destination = projectDestination(requested)
  if (destination && projects.some((p) => p.id === destination.split('/')[2])) return destination
  return !consultant && projects.length === 1 ? roomPath(projects[0].id) : null
}

export function validSignInEmail(address: string): boolean {
  return address.length <= 254 && /^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$/.test(address)
}

// A language chosen on the sign-in page, before pressing "Sign in", is saved to
// the person's account. If they did not touch the switch, or chose the language
// the account already has, nothing is saved and the account's language stays.
export function languageToSave(chosen: Lang | null, accountLanguage: Lang): Lang | null {
  return chosen !== null && chosen !== accountLanguage ? chosen : null
}
