import { useEffect, useState } from 'react'
import { useLocation } from 'react-router-dom'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { TextArea } from '../components/Field'
import { Pill } from '../components/Pill'
import { isOff } from '../state/aiMode'
import type { AgentRole, AgentRun, Room } from '../state/context'
import { MAX_TOPIC_LENGTH, latestRun, runWorking, sendBlock, suggestedText } from '../state/specialistRules'
import { useStore } from '../state/store'
import type { DraftsView } from '../state/useDraftFeed'
import { fill } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { draftError } from './draftErrors'
import { RunResult } from './RunResult'
import styles from './Specialists.module.css'
import queueStyles from './Queue.module.css'

const s = c.specialists

// Burak's specialists on his queue page, in both builds: ask each one, and read its latest answer.
// Only he sees this, and it is not counted in the queue's badge. The runs come from the drafts feed.
export function SpecialistsSection({ room, drafts }: { room: Room; drafts: DraftsView }) {
  return (
    <Card>
      <div className={queueStyles.pills}>
        <Pill tone="neutral">{s.heading}</Pill>
        <Pill tone="amber">{s.private}</Pill>
      </div>
      <p className={queueStyles.meta}>{s.hint}</p>
      <Specialist role="clarity_reviewer" room={room} drafts={drafts} />
      <Specialist role="domain_specialist" room={room} drafts={drafts} />
    </Card>
  )
}

function Specialist({ role, room, drafts }: { role: AgentRole; room: Room; drafts: DraftsView }) {
  const store = useStore()
  const reviewer = role === 'clarity_reviewer'
  const text = reviewer ? s.reviewer : s.domain
  const run = latestRun(drafts.agentRuns, role)
  const working = runWorking(run)
  const [topic, setTopic] = useState('')
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)

  // "Call specialist" in the discussion's menu lands here with the topic field ready to type in.
  const called = (useLocation().state as { callSpecialist?: boolean } | null)?.callSpecialist === true
  useEffect(() => {
    if (called && !reviewer) {
      const field = document.getElementById(`topic-${role}`)
      field?.scrollIntoView({ block: 'center' })
      field?.focus()
    }
  }, [called, reviewer, role])

  const clean = topic.trim()
  const canAsk = !busy && !working && (reviewer || (clean !== '' && clean.length <= MAX_TOPIC_LENGTH))

  const ask = async () => {
    if (!canAsk) return
    setBusy(true)
    setProblem(null)
    try {
      await store.askSpecialist(room.id, role, reviewer ? undefined : clean)
      if (!reviewer) setTopic('')
    } catch (failure) {
      setProblem(draftError(failure))
    } finally {
      setBusy(false)
      drafts.refresh()
    }
  }

  return (
    <div className={styles.block}>
      <p className={styles.label}>{text.name}</p>
      <p className={styles.note}>{text.hint}</p>

      {!reviewer && (
        <div className={styles.askRow}>
          <label htmlFor={`topic-${role}`}>{s.domain.topicLabel}</label>
          <TextArea
            id={`topic-${role}`}
            value={topic}
            onChange={(event) => setTopic(event.target.value)}
            maxLength={MAX_TOPIC_LENGTH}
            rows={2}
          />
          <p className={styles.note}>{fill(s.domain.topicHint, { max: String(MAX_TOPIC_LENGTH) })}</p>
        </div>
      )}

      {problem && (
        <div className={styles.notice} role="alert">
          <NoticeBox tone="amber">{problem}</NoticeBox>
        </div>
      )}
      <div className={styles.actions}>
        <Button
          variant={run ? 'secondary' : 'primary'}
          size="sm"
          icon="assistant"
          disabled={!canAsk}
          onClick={() => void ask()}
        >
          {text.ask}
        </Button>
      </div>

      {working && <p role="status">{fill(s.working, { name: text.name })}</p>}
      {run?.state === 'failed' && <p>{s.failed[run.failureReason ?? 'error']}</p>}
      {run?.state === 'done' && <LatestResult run={run} room={room} drafts={drafts} />}
    </div>
  )
}

function LatestResult({ run, room, drafts }: { run: AgentRun; room: Room; drafts: DraftsView }) {
  const store = useStore()
  const [busy, setBusy] = useState(false)
  const [sent, setSent] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)

  const active = room.conversations.find((conversation) => conversation.state === 'active')
  const block = sendBlock(run, {
    activeNumber: active?.number ?? null,
    aiOff: isOff(active),
    drafts: drafts.drafts,
  })
  const canSend = suggestedText(run) !== null

  const send = async () => {
    if (busy || sent || block) return
    setBusy(true)
    setProblem(null)
    try {
      await store.sendRunToQueue(room.id, run.id)
      setSent(true)
    } catch (failure) {
      setProblem(draftError(failure))
    } finally {
      setBusy(false)
      drafts.refresh()
    }
  }

  return (
    <div className={styles.block}>
      {run.stale && (
        <div className={styles.notice}>
          <NoticeBox tone="amber">{s.stale}</NoticeBox>
        </div>
      )}
      <RunResult run={run} />
      {__DEMO__ && <p className={styles.note}>{demoConsultant.queue.specialistNote}</p>}
      {problem && (
        <div className={styles.notice} role="alert">
          <NoticeBox tone="amber">{problem}</NoticeBox>
        </div>
      )}
      {canSend && (
        <>
          <div className={styles.actions}>
            <Button variant="primary" size="sm" icon="send" disabled={busy || sent || block !== null} onClick={() => void send()}>
              {s.send}
            </Button>
          </div>
          {sent ? <p role="status">{s.sent}</p> : block && <p className={styles.note}>{s.cannotSend[block]}</p>}
        </>
      )}
    </div>
  )
}
