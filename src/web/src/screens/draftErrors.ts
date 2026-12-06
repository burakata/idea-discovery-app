// What Burak is told when a call about a draft is refused. English only.
import { ApiError } from '../api/client'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'

export function draftError(failure: unknown): string {
  // The demo's own refusal: its scripted lines have run out.
  if (__DEMO__ && failure instanceof ApiError && failure.code === 'demo_script_done') return demoConsultant.scriptDone
  return c.errors[failure instanceof ApiError ? failure.consultantKey : 'generic']
}

// A refused call may mean the list on screen is out of date, so it is read again.
export const refusedWith409 = (failure: unknown): boolean => failure instanceof ApiError && failure.status === 409
