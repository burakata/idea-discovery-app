// Burak's facilitator commands (PRD R17): the keys the API accepts, and the rules around them.
// Four go to the Lead as a chat draft, three go to the Clarity Reviewer as a focus.
export const leadCommands = ['clarify', 'real-example', 'pause-questions', 'correct'] as const
export type LeadCommand = (typeof leadCommands)[number]

export const reviewerFocuses = ['find-gaps', 'check-agreement', 'review-pacing'] as const
export type ReviewerFocus = (typeof reviewerFocuses)[number]

export const isLeadCommand = (value: unknown): value is LeadCommand =>
  typeof value === 'string' && (leadCommands as readonly string[]).includes(value)

export const isReviewerFocus = (value: unknown): value is ReviewerFocus =>
  typeof value === 'string' && (reviewerFocuses as readonly string[]).includes(value)

// The API stores a reviewer's focus where the Domain Specialist's topic goes (the run's purpose).
// A reviewer run with a known focus has a focus and no topic; anything else keeps its purpose.
export function splitPurpose(
  role: 'clarity_reviewer' | 'domain_specialist' | 'summary_editor',
  purpose: string | null,
): { purpose: string | null; focus: ReviewerFocus | null } {
  return role === 'clarity_reviewer' && isReviewerFocus(purpose)
    ? { purpose: null, focus: purpose }
    : { purpose, focus: null }
}
