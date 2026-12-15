import { useState } from 'react'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { Card, Empty, NoticeBox } from '../components/Card'
import { Pill } from '../components/Pill'
import type { AgentRun } from '../state/context'
import { useDrafts } from '../state/useDraftFeed'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { RunResult } from './RunResult'
import styles from './Specialists.module.css'

const a = c.activity

// Burak's AI activity: every time a specialist was asked, newest first. Only he sees it; the route
// sends everyone else away and owners have no feed to read it from.
export default function Activity() {
  const drafts = useDrafts()
  const runs = drafts?.agentRuns ?? []

  return (
    <Page narrow>
      <PageTitle title={a.title} sub={a.sub} />
      <div className={styles.notice}>
        <NoticeBox>{a.private}</NoticeBox>
      </div>
      {drafts?.retrying && (
        <div role="status" className={styles.notice}>
          <NoticeBox tone="amber">{c.errors.network}</NoticeBox>
        </div>
      )}
      {!drafts?.loaded ? (
        <Empty>{a.loading}</Empty>
      ) : runs.length === 0 ? (
        <Empty>{a.empty}</Empty>
      ) : (
        <ul className={styles.log}>
          {runs.map((run) => (
            <li key={run.id}>
              <RunCard run={run} />
            </li>
          ))}
        </ul>
      )}
    </Page>
  )
}

function RunCard({ run }: { run: AgentRun }) {
  const { time } = useT()
  const [open, setOpen] = useState(false)
  const name = {
    clarity_reviewer: c.specialists.reviewer.name,
    domain_specialist: c.specialists.domain.name,
    summary_editor: c.specialists.editor,
    visual_mapper: c.specialists.mapper,
  }[run.role]
  const { context } = run
  const read =
    context.lastMessage > 0
      ? fill(a.read, { first: String(context.firstMessage), last: String(context.lastMessage) })
      : a.readNone

  return (
    <Card>
      <div className={styles.pills}>
        <Pill tone="info">{name}</Pill>
        <Pill tone={run.state === 'done' ? 'green' : run.state === 'failed' ? 'amber' : 'neutral'}>
          {a.state[run.state]}
        </Pill>
        {run.stale && <Pill tone="amber">{c.specialists.stale}</Pill>}
      </div>
      <div className={styles.facts}>
        <p>
          <strong>{a.askedBy}</strong> {run.askedBy === 'lead' ? a.theAssistant : a.you}
        </p>
        {run.focus && (
          <p>
            <strong>{c.facilitator.focusLabel}</strong> {c.facilitator.focuses[run.focus].label}
          </p>
        )}
        {run.purpose && (
          <p>
            <strong>{a.about}</strong> {run.purpose}
          </p>
        )}
        {run.output && (
          <p>
            <strong>{a.about}</strong>{' '}
            {run.output === 'nextGuide'
              ? `${c.ideaPage.nextTitle} (${fill(c.outputDrafts.pastConversation, { number: String(run.outputConversation) })})`
              : {
                  jobFlow: c.ideaPage.flowTitle,
                  similarBusinesses: c.ideaPage.similarTitle,
                  ideaSnapshot: c.ideaPage.snapshotTitle,
                }[run.output]}
          </p>
        )}
        <p>{fill(a.discussion, { number: String(run.conversationNumber) })}</p>
        <details className={styles.details}>
          <summary>{a.details}</summary>
          <p>
            {[
              read,
              ...(context.leftOut > 0 ? [fill(a.leftOut, { count: String(context.leftOut) })] : []),
              ...(context.summaryIncluded ? [a.summaryIncluded] : []),
              ...(context.instructionsVersion !== null
                ? [fill(a.instructions, { version: String(context.instructionsVersion) })]
                : []),
            ].join(' · ')}
          </p>
        </details>
        <p>
          {[
            ...(run.createdAt ? [fill(a.asked, { time: time(run.createdAt) })] : []),
            ...(run.state === 'done' && run.updatedAt ? [fill(a.finished, { time: time(run.updatedAt) })] : []),
          ].join(' · ')}
        </p>
        {run.state === 'failed' && <p>{c.specialists.failed[run.failureReason ?? 'error']}</p>}
      </div>
      {run.state === 'done' && (
        <>
          <Button variant="quiet" size="sm" aria-expanded={open} onClick={() => setOpen(!open)}>
            {open ? a.hideAnswer : a.showAnswer}
          </Button>
          {open && (
            <div className={styles.block}>
              <RunResult run={run} />
              {__DEMO__ && <p className={styles.note}>{demoConsultant.queue.specialistNote}</p>}
            </div>
          )}
        </>
      )}
    </Card>
  )
}
