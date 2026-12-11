// What the print version holds, as plain code so it can be tested: whether there is anything to
// print, and the shared summary's three groups with who answered how and the corrections owners
// wrote (they are part of the summary, PRD R13). It never carries a source message (PRD A14).
import type { Lang } from '../languages'
import type { IdeaPageContent, SummaryGroup, SummaryKind, SummaryStatement } from '../state/context'

export interface PrintReaction {
  name: string
  kind: SummaryKind
  left: boolean
  // The words that were answered, when the statement has been reworded since.
  earlier: string | null
  // As written, with its translation when the reader's language differs.
  correction: { text: string; language: Lang; translation: string | null } | null
}

export interface PrintStatement {
  id: string
  // Counted on across the groups, so a statement can be named from paper.
  number: number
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
  let number = 0
  return order
    .map((group) => ({
      group,
      statements: statements
        .filter((statement) => statement.group === group)
        .map((statement) => ({
          id: statement.id,
          number: ++number,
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
            correction:
              reaction.kind === 'notRight' && reaction.correction
                ? {
                    text: reaction.correction.text,
                    language: reaction.correction.language,
                    translation:
                      reaction.correction.language !== lang ? (reaction.correction.translation ?? null) : null,
                  }
                : null,
          })),
        })),
    }))
    .filter((group) => group.statements.length > 0)
}
