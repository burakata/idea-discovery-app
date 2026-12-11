// What the print version holds, as plain code so it can be tested: whether there is anything to
// print, and the shared summary's three groups with who answered how. It never carries a source
// message or what an owner wrote with an answer (PRD A14): only the statements and the answers.
import type { Lang } from '../languages'
import type { IdeaPageContent, SummaryGroup, SummaryKind, SummaryStatement } from '../state/context'

export interface PrintReaction {
  name: string
  kind: SummaryKind
  left: boolean
  // The words that were answered, when the statement has been reworded since.
  earlier: string | null
}

export interface PrintStatement {
  id: string
  text: string
  confirmed: { name: string; at: string } | null
  reactions: PrintReaction[]
}

export interface PrintGroup {
  group: SummaryGroup
  statements: PrintStatement[]
}

// The title and introduction alone are not worth a printed page.
export const hasPrintContent = (
  content: Pick<IdeaPageContent, 'jobFlow' | 'understanding' | 'similarBusinesses'>,
  hasStatements: boolean,
): boolean =>
  hasStatements ||
  content.jobFlow.length > 0 ||
  content.understanding.length > 0 ||
  content.similarBusinesses.length > 0

// Confirmed, early interpretations, open questions, in that order; an empty group is left out.
export function printGroups(statements: SummaryStatement[], lang: Lang): PrintGroup[] {
  const order: SummaryGroup[] = ['confirmed', 'early', 'open']
  return order
    .map((group) => ({
      group,
      statements: statements
        .filter((statement) => statement.group === group)
        .map((statement) => ({
          id: statement.id,
          text: statement.text[lang],
          confirmed:
            group === 'confirmed' && statement.confirmedAt
              ? { name: statement.confirmedByName ?? '', at: statement.confirmedAt }
              : null,
          reactions: statement.reactions.map((reaction) => ({
            name: reaction.person.name,
            kind: reaction.kind,
            left: reaction.person.left,
            earlier: reaction.earlierText?.[lang] ?? null,
          })),
        })),
    }))
    .filter((group) => group.statements.length > 0)
}
