import { useEffect, useRef, useState } from 'react'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { Pill } from '../components/Pill'
import type { Room } from '../state/context'
import { proposalsWriting } from '../state/draftRules'
import { useStore } from '../state/store'
import { fill } from '../strings'
import type { DraftsView } from '../state/useDraftFeed'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { draftError } from './draftErrors'
import { ConfirmDialog } from './PeopleDialogs'
import { ProposalCard } from './ProposalCard'
import styles from './Queue.module.css'

const p = c.proposals

// The Lead's suggestions for the shared summary on Burak's queue, in both builds: the button that
// asks for them, the state of the run, and one card for each suggestion that waits. Asking works in
// every AI mode. The list comes from the drafts feed (one loop for the page and its badge).
export function SummarySuggestions({ room, drafts }: { room: Room; drafts: DraftsView }) {
  const store = useStore()
  const { run, proposals } = drafts.proposals
  const writing = proposalsWriting(drafts.proposals)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)

  // Which statements are open questions now, so a reword that answers one says so. A failed read
  // only loses that label.
  const latest = useRef(store)
  latest.current = store
  const [openIds, setOpenIds] = useState<ReadonlySet<string>>(new Set())
  const wording = proposals.map((proposal) => proposal.id).join()
  useEffect(() => {
    if (!wording) return
    let current = true
    latest.current.loadSummary(room.id).then(
      (statements) => {
        if (!current) return
        setOpenIds(
          new Set(statements.filter((statement) => statement.group === 'open').map((statement) => statement.id)),
        )
      },
      () => {},
    )
    return () => {
      current = false
    }
  }, [room.id, wording])

  // A new run closes what waits, so Burak is asked first only then.
  const [confirming, setConfirming] = useState(false)

  const ask = async () => {
    if (busy || writing) return
    setConfirming(false)
    setBusy(true)
    setProblem(null)
    try {
      await store.askForProposals(room.id)
    } catch (failure) {
      setProblem(draftError(failure))
    } finally {
      setBusy(false)
      drafts.refresh()
    }
  }

  const failed = run?.state === 'failed'
  const nothing = run?.state === 'done' && proposals.length === 0

  return (
    <>
      <Card>
        <div className={styles.pills}>
          <Pill tone="neutral">{p.heading}</Pill>
          {__DEMO__ && <Pill tone="amber">{demoConsultant.scripted}</Pill>}
        </div>
        <p className={styles.meta}>{p.hint}</p>
        {writing && <p role="status">{p.writing}</p>}
        {failed && <p>{p.failed[run.failureReason ?? 'error']}</p>}
        {nothing && <p role="status">{p.nothingNew}</p>}
        {problem && (
          <div className={styles.notice} role="alert">
            <NoticeBox tone="amber">{problem}</NoticeBox>
          </div>
        )}
        <div className={styles.actions}>
          <Button
            variant={proposals.length > 0 ? 'secondary' : 'primary'}
            size="sm"
            icon="assistant"
            disabled={busy || writing}
            onClick={() => (proposals.length > 0 ? setConfirming(true) : void ask())}
          >
            {failed ? p.askAgain : p.ask}
          </Button>
        </div>
        {__DEMO__ && <p className={styles.done}>{demoConsultant.queue.proposalNote}</p>}
      </Card>

      {confirming && (
        <ConfirmDialog
          title={p.replaceTitle}
          body={proposals.length === 1 ? p.replaceOne : fill(p.replaceMany, { count: String(proposals.length) })}
          confirmLabel={p.replaceConfirm}
          busy={busy}
          error={null}
          onConfirm={() => void ask()}
          onClose={() => setConfirming(false)}
        />
      )}

      {proposals.length > 0 && (
        <ul className={styles.items}>
          {proposals.map((proposal) => (
            <ProposalCard
              key={proposal.id}
              roomId={room.id}
              proposal={proposal}
              rewordsOpenQuestion={proposal.statementId !== null && openIds.has(proposal.statementId)}
              drafts={drafts}
            />
          ))}
        </ul>
      )}
    </>
  )
}
