// Small rules of the specialists on Burak's screens, as plain code so they can be tested.
import type { AgentRole, AgentRun, DraftableKind, Draft } from './context'
import { hasOpenDraft } from './draftRules'

// The longest topic the Domain Specialist takes; the API refuses more.
export const MAX_TOPIC_LENGTH = 500
// The longest focus a comparison takes; the API refuses more.
export const MAX_FOCUS_LENGTH = 400

// Which role drafts each output, as the API has it.
export const draftRoles: Record<DraftableKind, AgentRole> = {
  jobFlow: 'visual_mapper',
  similarBusinesses: 'domain_specialist',
  ideaSnapshot: 'summary_editor',
  nextGuide: 'summary_editor',
}

// The newest run of a role (the list is newest first), whatever its state. Drafts of outputs are not
// counted: they are reviewed on the idea page.
export const latestRun = (runs: AgentRun[], role: AgentRole): AgentRun | undefined =>
  runs.find((run) => run.role === role && !run.output)

// Whether a run is being written now: the list is read again meanwhile.
export const runWorking = (run: AgentRun | undefined): boolean => run?.state === 'queued' || run?.state === 'drafting'

export const anyRunWorking = (runs: AgentRun[]): boolean => runs.some(runWorking)

// The owner-facing words a finished run suggests; the same rule as the server's to-queue.
export function suggestedText(run: Pick<AgentRun, 'state' | 'result'>): string | null {
  const result = run.state === 'done' ? run.result : null
  if (result?.role === 'domain_specialist') return `${result.explanation}\n\n${result.question}`
  if (result?.role === 'clarity_reviewer' && result.nextAction.kind !== 'none') return result.nextAction.text
  return null
}

export type SendBlock = 'off' | 'draftWaiting' | 'finished'

// Why "Send to my queue" cannot be pressed now, or null when it can. The server refuses the same.
export function sendBlock(
  run: AgentRun,
  where: { activeNumber: number | null; aiOff: boolean; drafts: Draft[] },
): SendBlock | null {
  if (where.activeNumber === null || run.conversationNumber !== where.activeNumber) return 'finished'
  if (where.aiOff) return 'off'
  if (hasOpenDraft(where.drafts)) return 'draftWaiting'
  return null
}
