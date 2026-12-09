import { describe, expect, it } from 'vitest'
import type { SummaryProposal } from '../state/context'
import { proposalEdit } from './summaryRules'

const proposal: SummaryProposal = {
  id: 'p1',
  action: 'add',
  group: 'early',
  text: { en: 'Cooks may sell on weekends.', tr: 'Yemek yapanlar hafta sonu satabilir.' },
  statementId: null,
  statementText: null,
  stale: false,
  sources: [],
}

describe('what Burak changed in a suggestion', () => {
  it('is nothing when he changed nothing, so it goes as the Lead wrote it', () => {
    expect(proposalEdit(proposal, proposal.text, 'early')).toBeUndefined()
    // Spaces around the words are not a change.
    expect(
      proposalEdit(proposal, { en: ' Cooks may sell on weekends. ', tr: proposal.text.tr }, 'early'),
    ).toBeUndefined()
  })

  it('names only the group when only the group changed', () => {
    expect(proposalEdit(proposal, proposal.text, 'open')).toEqual({ group: 'open' })
  })

  it('sends both languages when either text changed', () => {
    expect(proposalEdit(proposal, { en: 'Cooks may sell at any time.', tr: proposal.text.tr }, 'early')).toEqual({
      text: { en: 'Cooks may sell at any time.', tr: proposal.text.tr },
    })
  })
})
