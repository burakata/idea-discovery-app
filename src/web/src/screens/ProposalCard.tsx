import { useEffect, useState } from 'react'
import { MAX_SUMMARY_TEXT } from '../api/summary'
import { Button } from '../components/Button'
import { Card, NoticeBox } from '../components/Card'
import { Select, TextArea } from '../components/Field'
import { TranslationLine } from '../components/MessageBubble'
import { Pill } from '../components/Pill'
import { LANGS, otherLang } from '../languages'
import type { Bilingual } from '../projects/types'
import type { SummaryProposal } from '../state/context'
import type { DraftsView } from '../state/useDraftFeed'
import { useStore } from '../state/store'
import { useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { draftError, refusedWith409 } from './draftErrors'
import { SourceList } from './SourceList'
import { proposalEdit, textFields } from './summaryRules'
import styles from './Queue.module.css'

const p = c.proposals

interface Props {
  roomId: string
  proposal: SummaryProposal
  // Whether the statement it rewords is an open question now: an early wording then answers it.
  rewordsOpenQuestion: boolean
  drafts: DraftsView
}

// One of the Lead's summary suggestions: what it would add or change, both languages, and the
// messages it rests on. The same card in both builds. Nothing reaches owners until Burak approves.
export function ProposalCard({ roomId, proposal, rewordsOpenQuestion, drafts }: Props) {
  const store = useStore()
  const { lang, pick } = useT()
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState<Bilingual>(proposal.text)
  const [group, setGroup] = useState(proposal.group)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  // The action went through; the list has not caught up yet, so nothing is pressed twice.
  const [sent, setSent] = useState(false)

  // The list is not read while Burak edits, so a poll cannot reset his text.
  const { setPaused } = drafts
  useEffect(() => {
    setPaused(editing)
    return () => setPaused(false)
  }, [editing, setPaused])

  const act = async (work: () => Promise<unknown>) => {
    if (busy) return
    setBusy(true)
    setProblem(null)
    try {
      await work()
      setSent(true)
      setEditing(false)
    } catch (failure) {
      setProblem(draftError(failure))
      if (refusedWith409(failure)) setEditing(false)
    } finally {
      setBusy(false)
      drafts.refresh()
    }
  }

  const startEdit = () => {
    setText(proposal.text)
    setGroup(proposal.group)
    setProblem(null)
    setEditing(true)
  }

  const reword = proposal.action === 'reword'
  const label = reword
    ? rewordsOpenQuestion && proposal.group === 'early'
      ? p.answeredQuestion
      : p.reworded
    : proposal.group === 'early'
      ? p.newStatement
      : p.newQuestion
  const blocked = busy || sent
  const missing = LANGS.some((language) => text[language].trim() === '')
  const shown = pick(proposal.text).text
  // The assistant wrote both versions, so the other one is named by its language, not called a translation.
  const other = proposal.text[otherLang(lang)]

  return (
    <li>
      <Card>
        <div className={styles.pills}>
          <Pill>{label}</Pill>
          {__DEMO__ && <Pill tone="amber">{demoConsultant.scripted}</Pill>}
        </div>

        {reword && proposal.statementText && (
          <>
            <p className={styles.meta}>{p.now}</p>
            <p className={styles.current}>{pick(proposal.statementText).text}</p>
            <p className={styles.meta}>{p.suggested}</p>
          </>
        )}

        {proposal.stale && (
          <div className={styles.notice}>
            <p className={styles.quiet}>{c.queue.stale}</p>
          </div>
        )}

        {editing ? (
          <div className={styles.form}>
            {textFields().map(({ lang: language, label: name }) => (
              <div key={language} className={styles.field}>
                <label htmlFor={`${proposal.id}-${language}`}>{name}</label>
                <TextArea
                  id={`${proposal.id}-${language}`}
                  lang={language}
                  rows={3}
                  value={text[language]}
                  maxLength={MAX_SUMMARY_TEXT}
                  onChange={(event) => setText({ ...text, [language]: event.target.value })}
                />
              </div>
            ))}
            <div className={styles.field}>
              <label htmlFor={`${proposal.id}-kind`}>{p.kindLabel}</label>
              <Select
                id={`${proposal.id}-kind`}
                value={group}
                onChange={(event) => setGroup(event.target.value === 'open' ? 'open' : 'early')}
              >
                <option value="early">{c.summary.kindEarly}</option>
                <option value="open">{c.summary.kindOpen}</option>
              </Select>
            </div>
          </div>
        ) : (
          <div className={styles.draft}>
            <p lang={lang}>{shown}</p>
            {other && !pick(proposal.text).missing && (
              <TranslationLine label={c.languages[otherLang(lang)]} text={other} />
            )}
          </div>
        )}

        {proposal.sources.length > 0 && (
          <div className={styles.sources}>
            <p className={styles.meta}>{p.restsOn}</p>
            <SourceList sources={proposal.sources} />
          </div>
        )}

        {problem && (
          <div className={styles.notice} role="alert">
            <NoticeBox tone="amber">{problem}</NoticeBox>
          </div>
        )}

        <div className={styles.actions}>
          <Button
            variant="primary"
            size="sm"
            icon="check"
            disabled={blocked || (editing && missing)}
            onClick={() =>
              void act(() =>
                store.approveProposal(roomId, proposal.id, editing ? proposalEdit(proposal, text, group) : undefined),
              )
            }
          >
            {c.queue.approve}
          </Button>
          {editing ? (
            <Button variant="quiet" size="sm" disabled={blocked} onClick={() => setEditing(false)}>
              {c.queue.cancel}
            </Button>
          ) : (
            <>
              <Button size="sm" icon="edit" disabled={blocked} onClick={startEdit}>
                {c.queue.edit}
              </Button>
              <Button
                variant="quiet"
                size="sm"
                icon="close"
                disabled={blocked}
                onClick={() => void act(() => store.rejectProposal(roomId, proposal.id))}
              >
                {c.queue.reject}
              </Button>
            </>
          )}
        </div>
      </Card>
    </li>
  )
}
