import { useEffect, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { Card, Empty, NoticeBox } from '../components/Card'
import { TextArea, TextInput } from '../components/Field'
import { TranslationLine } from '../components/MessageBubble'
import { Pill } from '../components/Pill'
import { LANGS } from '../languages'
import type { Bilingual } from '../projects/types'
import { draftRoles } from '../state/specialistRules'
import { useDemoStore } from '../state/demoStore'
import type { Draft, Room } from '../state/context'
import { isOff } from '../state/aiMode'
import { canReject, newestDraft, postedDrafts, queueView, waitingTotal } from '../state/draftRules'
import { cleanOptions, MAX_OPTION_LENGTH } from '../state/questionRules'
import { MAX_MESSAGE_LENGTH, roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { useDrafts, type DraftsView } from '../state/useDraftFeed'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { draftError, refusedWith409 } from './draftErrors'
import { DemoModeNote, DemoProposals, DemoScriptNote } from './QueueDemo'
import { RunResult } from './RunResult'
import { SpecialistsSection } from './SpecialistsSection'
import { SummarySuggestions } from './SummarySuggestions'
import styles from './Queue.module.css'

// Burak's queue: the AI assistant's newest draft, in both builds. Owners have no queue: the
// route sends them away before this screen, and they have no draft feed.
export default function Queue() {
  const room = useOutletContext<Room>()
  const drafts = useDrafts()
  // The demo's own count also holds its summary suggestions and job-flow proposals.
  const demoCount = __DEMO__ ? useDemoStore().state.rooms[room.id]?.queue.length ?? 0 : 0
  const outputDrafts = drafts?.outputDrafts ?? []

  const list = drafts?.drafts ?? []
  const newest = newestDraft(list)
  const posted = postedDrafts(list)
  // In Off nothing is asked for, approved or regenerated; the room's list says which mode.
  const off = isOff(room.conversations.find((conversation) => conversation.state === 'active'))
  // The summary suggestions and the demo's job-flow proposals fill the page on their own.
  const nothingElse =
    (!__DEMO__ || demoCount === 0) && (drafts?.proposals.proposals.length ?? 0) === 0 && outputDrafts.length === 0

  return (
    <Page narrow>
      <PageTitle
        title={c.queue.title}
        sub={c.queue.sub}
        count={{
          value: __DEMO__
            ? demoCount + outputDrafts.length
            : drafts
              ? waitingTotal(list, drafts.proposals, outputDrafts.length)
              : 0,
          label: c.nav.waiting,
        }}
      />

      {drafts?.retrying && (
        <div role="status">
          <NoticeBox tone="amber">{c.errors.network}</NoticeBox>
        </div>
      )}

      {off && (
        <div className={styles.stack}>
          <NoticeBox>{c.queue.aiOff}</NoticeBox>
        </div>
      )}

      <div className={styles.stack}>
        {!drafts?.loaded ? (
          <Empty>{c.queue.loading}</Empty>
        ) : newest && queueView(newest) !== 'empty' ? (
          // A new draft starts with a clean card: no edit or error left from the one before.
          <DraftCard key={newest.id} room={room} draft={newest} drafts={drafts} aiOff={off} />
        ) : (
          nothingElse &&
          posted.length === 0 && (
            <Empty>
              {c.queue.empty} {c.queue.emptyHint}
            </Empty>
          )
        )}

        {drafts?.loaded &&
          posted.map((draft) => <DraftCard key={draft.id} room={room} draft={draft} drafts={drafts} aiOff={off} />)}

        {outputDrafts.map((draft) => (
          <Card key={draft.id}>
            <div className={styles.pills}>
              <Pill tone="info">
                {
                  {
                    visual_mapper: c.specialists.mapper,
                    domain_specialist: c.specialists.domain.name,
                    summary_editor: c.specialists.editor,
                    clarity_reviewer: c.specialists.reviewer.name,
                  }[draftRoles[draft.output]]
                }
              </Pill>
              {__DEMO__ && <Pill tone="amber">{demoConsultant.scripted}</Pill>}
            </div>
            <p>
              {draft.output === 'nextGuide'
                ? fill(c.outputDrafts.guideWaiting, { number: String(draft.conversationNumber) })
                : {
                    jobFlow: c.outputDrafts.jobFlowWaiting,
                    similarBusinesses: c.outputDrafts.similarWaiting,
                    ideaSnapshot: c.outputDrafts.snapshotWaiting,
                  }[draft.output]}
            </p>
            <div className={styles.actions}>
              <Button variant="primary" size="sm" to={roomPath(room.id, 'idea-page')}>
                {c.outputDrafts.review}
              </Button>
            </div>
          </Card>
        ))}

        {drafts?.loaded && <SummarySuggestions room={room} drafts={drafts} />}
        {drafts?.loaded && <SpecialistsSection room={room} drafts={drafts} />}
        {__DEMO__ && <DemoProposals roomId={room.id} />}
        {__DEMO__ && <DemoModeNote />}
        {__DEMO__ && <DemoScriptNote roomId={room.id} />}
      </div>
    </Page>
  )
}

// "The assistant consulted the Clarity Reviewer", with what the specialist said on request.
function ConsultLine({ draft, drafts }: { draft: Draft; drafts: DraftsView }) {
  const [open, setOpen] = useState(false)
  const consult = draft.consult!
  const run = drafts.agentRuns.find((entry) => entry.id === consult.runId)
  const name = consult.role === 'clarity_reviewer' ? c.specialists.reviewer.name : c.specialists.domain.name
  return (
    <>
      <p className={styles.meta}>{fill(c.queue.consulted, { name })}</p>
      {run?.state === 'done' && (
        <>
          <Button variant="quiet" size="sm" aria-expanded={open} onClick={() => setOpen(!open)}>
            {open ? c.queue.hideConsult : c.queue.showConsult}
          </Button>
          {open && (
            <div className={styles.notice}>
              <RunResult run={run} />
              {__DEMO__ && <p className={styles.meta}>{demoConsultant.queue.specialistNote}</p>}
            </div>
          )}
        </>
      )}
    </>
  )
}

function DraftCard({ room, draft, drafts, aiOff }: { room: Room; draft: Draft; drafts: DraftsView; aiOff: boolean }) {
  const store = useStore()
  const { translationOf } = useT()
  const [answered, setAnswered] = useState<{
    name: string
    text: string
    translation: ReturnType<typeof translationOf>
  } | null>(null)
  const [editing, setEditing] = useState(false)
  const [text, setText] = useState('')
  // Burak's copy of the options while he edits; `touched` says whether to send them.
  const [options, setOptions] = useState<Bilingual[]>([])
  const [touched, setTouched] = useState(false)
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  // The action went through; the list has not caught up yet, so nothing is pressed twice.
  const [sent, setSent] = useState(false)
  const view = queueView(draft)

  // The owner message the draft answers, read from its conversation.
  useEffect(() => {
    setAnswered(null)
    if (!draft.answersMessageId) return
    let current = true
    store.readMessages(room.id, draft.conversationNumber).then(
      (page) => {
        const message = page.messages.find((entry) => entry.id === draft.answersMessageId)
        if (current && message) {
          setAnswered({
            name: message.authorName || c.queue.formerParticipant,
            text: message.text,
            // Shown only when there is one, like beneath a message in the discussion.
            translation: translationOf({
              lang: message.language,
              text: message.text,
              translation: message.translation ?? undefined,
            }),
          })
        }
      },
      () => {},
    )
    return () => {
      current = false
    }
    // The store's calls change identity with its state; the draft is what matters.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [room.id, draft.id, draft.answersMessageId, draft.conversationNumber])

  // The list is not read while Burak edits, so a poll cannot reset his text.
  const { pause } = drafts
  useEffect(() => {
    if (editing) return pause()
  }, [editing, pause])

  // Runs one action; the list is read again afterwards whatever happened, so a refusal
  // (the draft was dealt with elsewhere) shows the real state next to its line.
  const act = async (work: () => Promise<void>) => {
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

  const approve = (edited?: string, editedOptions?: Bilingual[] | null) =>
    act(() => store.approveDraft(room.id, draft.id, edited, editedOptions))
  const optionsValid = options.length === 0 || cleanOptions(options) !== null
  const changeOptions = (next: Bilingual[]) => {
    setOptions(next)
    setTouched(true)
  }
  const redraft = () => act(() => store.redraftDraft(room.id, draft.id))
  const reject = () => act(() => store.rejectDraft(room.id, draft.id))

  const startEdit = () => {
    setText(draft.text)
    setOptions(draft.options ?? [])
    setTouched(false)
    setProblem(null)
    setEditing(true)
  }

  const translation = translationOf({ lang: draft.language, text: draft.text, translation: draft.translation ?? undefined })
  // In Off the assistant does nothing, so only rejecting stays; the server refuses the rest too.
  const off = busy || sent
  const blocked = off || aiOff
  const ready = view === 'ready' || view === 'staleReady'
  const posted = view === 'published'
  const calledBy = answered ? fill(c.queue.calledBy, { name: answered.name }) : c.queue.calledWithLead

  return (
    <Card>
      <div className={styles.pills}>
        <Pill tone={posted ? 'green' : 'info'}>{posted ? c.queue.postedAutomatically : c.queue.draftMessage}</Pill>
        {draft.command && <Pill tone="neutral">{c.facilitator.commands[draft.command].label}</Pill>}
        {__DEMO__ && <Pill tone="amber">{demoConsultant.scripted}</Pill>}
      </div>

      {(ready || posted) && (
        <>
          {answered ? (
            <>
              <p className={styles.meta}>
                {draft.trigger === 'mention' ? calledBy : `${c.queue.replyTo} ${answered.name}`}
              </p>
              <blockquote className={styles.quote}>
                <p>{answered.text}</p>
                {answered.translation && <TranslationLine {...answered.translation} />}
              </blockquote>
            </>
          ) : (
            (draft.trigger === 'consultant' && <p className={styles.meta}>{c.queue.askedByYou}</p>) ||
            (draft.trigger === 'specialist' && <p className={styles.meta}>{c.queue.fromSpecialist}</p>) ||
            (draft.trigger === 'mention' && <p className={styles.meta}>{calledBy}</p>)
          )}
          {draft.consult && <ConsultLine draft={draft} drafts={drafts} />}
          {posted && <p className={styles.meta}>{c.queue.postedNote}</p>}
          {view === 'staleReady' && (
            <div className={styles.notice}>
              <NoticeBox tone="amber">{c.queue.stale}</NoticeBox>
            </div>
          )}
          {editing ? (
            <div className={styles.form}>
              <TextArea
                value={text}
                onChange={(event) => setText(event.target.value)}
                aria-label={c.queue.editLabel}
                rows={4}
                maxLength={MAX_MESSAGE_LENGTH}
                autoFocus
              />
              {options.length > 0 && (
                <>
                  <p className={styles.meta}>{c.queue.options}</p>
                  {options.map((option, index) => (
                    <div key={index} className={styles.option}>
                      {LANGS.map((code) => (
                        <TextInput
                          key={code}
                          value={option[code]}
                          maxLength={MAX_OPTION_LENGTH}
                          aria-label={fill(c.queue.optionLabel, { number: String(index + 1), language: c.languages[code] })}
                          onChange={(event) =>
                            changeOptions(
                              options.map((entry, at) => (at === index ? { ...entry, [code]: event.target.value } : entry)),
                            )
                          }
                        />
                      ))}
                      <Button
                        variant="quiet"
                        size="sm"
                        icon="close"
                        onClick={() => changeOptions(options.filter((_, at) => at !== index))}
                      >
                        {fill(c.queue.removeOption, { number: String(index + 1) })}
                      </Button>
                    </div>
                  ))}
                  <Button size="sm" onClick={() => changeOptions([])}>
                    {c.queue.plainQuestion}
                  </Button>
                  <p className={styles.quiet}>{c.queue.appOptions}</p>
                </>
              )}
              {!optionsValid && <NoticeBox tone="amber">{c.queue.optionsInvalid}</NoticeBox>}
            </div>
          ) : (
            <div className={styles.draft}>
              <p>{draft.text}</p>
              {translation && <TranslationLine {...translation} />}
              {draft.options && (
                <>
                  <p className={styles.meta}>{c.queue.options}</p>
                  <ul>
                    {draft.options.map((option, index) => (
                      <li key={index}>{LANGS.map((code) => option[code]).join(' · ')}</li>
                    ))}
                  </ul>
                  <p className={styles.quiet}>{c.queue.appOptions}</p>
                </>
              )}
            </div>
          )}
        </>
      )}

      {(view === 'writing' || view === 'noReply') && (
        <p role="status">{view === 'writing' ? c.queue.writing : c.queue.noReply}</p>
      )}
      {view === 'failed' && <p>{c.queue.failed[draft.failureReason ?? 'error']}</p>}

      {problem && (
        <div className={styles.notice} role="alert">
          <NoticeBox tone="amber">{problem}</NoticeBox>
        </div>
      )}

      <div className={styles.actions}>
        {view === 'ready' && !editing && (
          <>
            <Button variant="primary" size="sm" icon="check" disabled={blocked} onClick={() => void approve()}>
              {c.queue.approve}
            </Button>
            <Button size="sm" icon="edit" disabled={blocked} onClick={startEdit}>
              {c.queue.edit}
            </Button>
          </>
        )}
        {view === 'ready' && editing && (
          <>
            <Button
              variant="primary"
              size="sm"
              icon="check"
              disabled={blocked || !text.trim() || !optionsValid}
              onClick={() => void approve(text, touched ? (options.length ? options : null) : undefined)}
            >
              {c.queue.approve}
            </Button>
            <Button variant="quiet" size="sm" disabled={off} onClick={() => setEditing(false)}>
              {c.queue.cancel}
            </Button>
          </>
        )}
        {view === 'staleReady' && (
          <>
            <Button variant="primary" size="sm" disabled={blocked} onClick={() => void redraft()}>
              {c.queue.regenerate}
            </Button>
            <Button size="sm" icon="check" disabled={blocked} onClick={() => void approve()}>
              {c.queue.approveAnyway}
            </Button>
          </>
        )}
        {view === 'failed' && (
          <Button variant="primary" size="sm" disabled={blocked} onClick={() => void redraft()}>
            {c.queue.retry}
          </Button>
        )}
        {view === 'noReply' && (
          <Button variant="primary" size="sm" disabled={blocked} onClick={() => void redraft()}>
            {c.queue.regenerate}
          </Button>
        )}
        {canReject(view) && !editing && (
          <Button variant="quiet" size="sm" icon="close" disabled={off} onClick={() => void reject()}>
            {c.queue.reject}
          </Button>
        )}
      </div>
    </Card>
  )
}
