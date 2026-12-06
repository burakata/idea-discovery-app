// The demo's own queue pieces: the summary and job-flow proposals, the automatic switch and
// the note about the scripted lines. They stand in for features that come later (the
// assistant proposing summary and job-flow changes, automatic chat replies); the api build
// leaves this file out (Queue.tsx only uses it behind __DEMO__).
import { useState, type ReactNode } from 'react'
import { Button } from '../components/Button'
import { Card } from '../components/Card'
import { Switch, TextArea, TextInput } from '../components/Field'
import { JobFlowStep } from '../components/JobFlow'
import { TranslationLine } from '../components/MessageBubble'
import { Pill } from '../components/Pill'
import { scriptLine } from '../demo/script'
import { otherLang } from '../languages'
import type { Text } from '../projects/types'
import { useDemoStore } from '../state/demoStore'
import type { QueueItem, Source } from '../state/types'
import { useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import styles from './Queue.module.css'

const d = demoConsultant.queue

export function DemoAutoSwitch({ roomId }: { roomId: string }) {
  const { state, dispatch } = useDemoStore()
  return (
    <Card className={styles.auto}>
      <div>
        <strong>{d.autoTitle}</strong>
        <p>{d.autoBody}</p>
        <p>{d.autoLater}</p>
      </div>
      <Switch
        checked={state.rooms[roomId].autoReply}
        onChange={(on) => dispatch({ type: 'autoSwitch', roomId, on })}
        label={d.autoTitle}
      />
    </Card>
  )
}

// Said once the scripted lines are used up, so Burak knows why no new draft comes.
export function DemoScriptNote({ roomId }: { roomId: string }) {
  const { state } = useDemoStore()
  if (scriptLine(state.rooms[roomId].scriptIndex)) return null
  return <p className={styles.done}>{demoConsultant.scriptDone}</p>
}

// The proposals that are not chat drafts. Chat drafts go through the store, as in the api build.
export function DemoProposals({ roomId }: { roomId: string }) {
  const { state, dispatch } = useDemoStore()
  const { t, lang, pick, personName } = useT()
  const [editing, setEditing] = useState<string | null>(null)
  const [text, setText] = useState('')
  const [what, setWhat] = useState('')

  const room = state.rooms[roomId]
  const proposals = room.queue.filter((item) => item.kind !== 'message')
  if (proposals.length === 0) return null

  const startEdit = (item: QueueItem) => {
    setEditing(item.id)
    if (item.kind === 'statement') setText(pick(item.text).text)
    else if (item.kind === 'jobFlow') {
      setText(pick(item.who).text)
      setWhat(pick(item.what).text)
    }
  }

  const source = ({ saidBy, quote }: Source) => (
    <p className={styles.source}>
      <span>{d.restsOn}</span> {personName(state.people[saidBy])}: “{quote}”
    </p>
  )

  // The other language of a proposal, so Burak can check both before approving.
  const otherLanguage = (value: Text) => {
    const other = value[otherLang(lang)]
    if (pick(value).missing || !other) return undefined
    // The assistant wrote both versions, so this one is named, not called a translation.
    return <TranslationLine label={c.languages[otherLang(lang)]} text={other} />
  }

  const renderItem = (item: QueueItem) => {
    let label: string
    let body: ReactNode

    if (item.kind === 'statement') {
      const replaced = room.statements.find((statement) => statement.id === item.replaces)
      label = replaced
        ? replaced.group === 'open' && item.group === 'early'
          ? d.answeredQuestion
          : d.rewordedStatement
        : item.group === 'early'
          ? d.proposedStatement
          : d.proposedQuestion
      body = (
        <>
          {replaced && (
            <>
              <p className={styles.meta}>{d.now}</p>
              <p className={styles.current}>{pick(replaced.text).text}</p>
              <p className={styles.meta}>{d.proposed}</p>
            </>
          )}
          <div className={styles.draft}>
            <p>{pick(item.text).text}</p>
            {otherLanguage(item.text)}
          </div>
          {source(item.source)}
        </>
      )
    } else if (item.kind === 'jobFlow') {
      label = d.jobFlowChange
      const current = room.jobFlow.find((step) => step.id === item.stepId)
      body = (
        <>
          <div className={styles.change}>
            {current && (
              <div>
                <p className={styles.meta}>{d.now}</p>
                <ul>
                  <JobFlowStep
                    step={{ ...current, who: pick(current.who).text, what: pick(current.what).text }}
                    unknownLabel={t.idea.unknownStep}
                  />
                </ul>
              </div>
            )}
            <div>
              <p className={styles.meta}>{d.proposed}</p>
              <ul>
                <JobFlowStep
                  step={{
                    id: item.id,
                    icon: current?.icon ?? 'people',
                    who: pick(item.who).text,
                    what: pick(item.what).text,
                    unknown: item.unknown ?? false,
                    note: otherLanguage(item.what),
                  }}
                  unknownLabel={t.idea.unknownStep}
                />
                {item.stillUnknown && (
                  <JobFlowStep
                    step={{
                      id: `${item.id}-unknown`,
                      icon: current?.icon ?? 'people',
                      who: pick(item.stillUnknown.who).text,
                      what: pick(item.stillUnknown.what).text,
                      unknown: true,
                    }}
                    unknownLabel={t.idea.unknownStep}
                  />
                )}
              </ul>
            </div>
          </div>
          {item.source && source(item.source)}
        </>
      )
    } else {
      return null
    }

    return (
      <li key={item.id}>
        <Card>
          <div className={styles.pills}>
            <Pill>{label}</Pill>
          </div>
          {editing === item.id ? (
            <div className={styles.form}>
              {item.kind === 'jobFlow' ? (
                <>
                  <label htmlFor={`who-${item.id}`}>{d.who}</label>
                  <TextInput id={`who-${item.id}`} value={text} onChange={(event) => setText(event.target.value)} />
                  <label htmlFor={`what-${item.id}`}>{d.what}</label>
                  <TextArea id={`what-${item.id}`} value={what} onChange={(event) => setWhat(event.target.value)} />
                </>
              ) : (
                <TextArea
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  aria-label={label}
                  rows={3}
                  autoFocus
                />
              )}
              <div className={styles.actions}>
                <Button
                  variant="primary"
                  size="sm"
                  disabled={!text.trim()}
                  onClick={() => {
                    dispatch({
                      type: 'editItem',
                      roomId,
                      itemId: item.id,
                      lang,
                      text: text.trim(),
                      what: what.trim(),
                    })
                    setEditing(null)
                  }}
                >
                  {d.save}
                </Button>
                <Button variant="quiet" size="sm" onClick={() => setEditing(null)}>
                  {c.queue.cancel}
                </Button>
              </div>
            </div>
          ) : (
            <>
              {body}
              <div className={styles.actions}>
                <Button
                  variant="primary"
                  size="sm"
                  icon="check"
                  onClick={() => dispatch({ type: 'approve', roomId, itemId: item.id })}
                >
                  {c.queue.approve}
                </Button>
                <Button size="sm" icon="edit" onClick={() => startEdit(item)}>
                  {c.queue.edit}
                </Button>
                <Button
                  variant="quiet"
                  size="sm"
                  icon="close"
                  onClick={() => dispatch({ type: 'reject', roomId, itemId: item.id })}
                >
                  {c.queue.reject}
                </Button>
              </div>
            </>
          )}
        </Card>
      </li>
    )
  }

  return <ul className={styles.items}>{proposals.map(renderItem)}</ul>
}
