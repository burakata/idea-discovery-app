import { useEffect, useRef, useState, type ReactNode } from 'react'
import { ApiError } from '../api/client'
import { Button } from '../components/Button'
import { TextInput } from '../components/Field'
import { NoticeBox } from '../components/Card'
import { Pill } from '../components/Pill'
import type { DraftableKind, OutputContents, OutputDraft, SavedOutput } from '../state/context'
import { blankOutput, cleanOutput, outputLines, validateOutput } from '../state/outputRules'
import { draftRoles, MAX_FOCUS_LENGTH, runWorking } from '../state/specialistRules'
import { useStore } from '../state/store'
import type { DraftsView } from '../state/useDraftFeed'
import { fill } from '../strings'
import { consultant as c } from '../strings/consultant'
import { demoConsultant } from '../strings/demo'
import { draftError } from './draftErrors'
import type { EditorProps } from './IdeaPageForm'
import { formGroups } from './projectFormRules'
import { Basis } from './RunResult'
import styles from './IdeaPageForm.module.css'

const d = c.outputDrafts

interface Props<K extends DraftableKind> {
  projectId: string
  kind: K
  // The next guide's conversation.
  conversation?: number
  saved: SavedOutput<K> | null
  drafts: DraftsView | null
  onApproved: () => void
  editor: (props: EditorProps<K>) => ReactNode
}

// "Draft with AI" for one output, and the AI's draft that waits, beside what owners see
// now. Nothing here reaches owners until Burak approves.
export function DraftWithAi<K extends DraftableKind>(props: Props<K>) {
  const { projectId, kind, conversation, drafts } = props
  const store = useStore()
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const [approved, setApproved] = useState(false)
  const [focus, setFocus] = useState('')
  const role = draftRoles[kind]

  // The feed is made again by every page visit; until it has read, nothing is known.
  const run = drafts?.agentRuns.find(
    (entry) =>
      entry.output === kind && (entry.outputConversation ?? undefined) === conversation,
  )
  // Each role writes one thing at a time.
  const writing = drafts?.agentRuns.some((entry) => entry.role === role && runWorking(entry)) ?? false
  const draft = drafts?.outputDrafts.find(
    (entry) => entry.output === kind && (entry.conversationNumber ?? undefined) === conversation,
  )

  const ask = async () => {
    if (busy || writing) return
    setBusy(true)
    setProblem(null)
    setApproved(false)
    try {
      await store.askSummaryEditor(projectId, kind, conversation, focus.trim() || undefined)
    } catch (failure) {
      setProblem(draftError(failure))
    } finally {
      setBusy(false)
      drafts?.refresh()
    }
  }

  return (
    <>
      {kind === 'similarBusinesses' && (
        <div className={styles.language}>
          <label htmlFor="comparison-focus">{d.focus}</label>
          <TextInput
            id="comparison-focus"
            value={focus}
            maxLength={MAX_FOCUS_LENGTH}
            onChange={(event) => setFocus(event.target.value)}
          />
        </div>
      )}
      <div className={styles.actions}>
        <Button variant="secondary" icon="assistant" disabled={!drafts?.loaded || busy || writing} onClick={ask}>
          {d.ask}
        </Button>
      </div>
      {runWorking(run) && (
        <p role="status" className={styles.hint}>
          {d.writing}
        </p>
      )}
      {run?.state === 'failed' && <p className={styles.hint}>{c.specialists.failed[run.failureReason ?? 'error']}</p>}
      {problem && (
        <div role="alert">
          <NoticeBox tone="amber">{problem}</NoticeBox>
        </div>
      )}
      {approved && !draft && (
        <p role="status" className={styles.hint}>
          {d.approved}
        </p>
      )}
      {draft && (
        // A new draft starts clean: no edit or error left from the one before.
        <DraftReview
          key={draft.id}
          {...props}
          draft={draft}
          onApproved={() => {
            setApproved(true)
            props.onApproved()
          }}
        />
      )}
    </>
  )
}

function DraftReview<K extends DraftableKind>({
  projectId,
  kind,
  saved,
  drafts,
  onApproved,
  editor,
  draft,
}: Props<K> & { draft: OutputDraft }) {
  const store = useStore()
  const [content, setContent] = useState(draft.content as OutputContents[K])
  const [busy, setBusy] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  // The action went through; the list has not caught up yet, so nothing is pressed twice.
  const [sent, setSent] = useState(false)
  const errors = validateOutput(kind, content)
  const empty = blankOutput(content)
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => {
    // The queue's "Review" link lands here.
    heading.current?.scrollIntoView({ block: 'nearest' })
  }, [])

  const act = async (work: () => Promise<void>, done?: () => void) => {
    if (busy) return
    setBusy(true)
    setProblem(null)
    try {
      await work()
      setSent(true)
      done?.()
    } catch (failure) {
      setProblem(failure instanceof ApiError && failure.code === 'not_ready' ? d.dealtWith : draftError(failure))
    } finally {
      setBusy(false)
      drafts?.refresh()
    }
  }

  const current = saved?.content
  return (
    <div className={styles.item}>
      <h3 ref={heading} className={styles.draftHeading}>
        {fill(d.heading, {
          role: { jobFlow: c.specialists.mapper, similarBusinesses: c.specialists.domain.name, ideaSnapshot: c.specialists.editor, nextGuide: c.specialists.editor }[kind],
        })}
      </h3>
      <div className={styles.actions}>
        <Pill tone="amber">{c.specialists.private}</Pill>
        {__DEMO__ && <Pill tone="amber">{demoConsultant.scripted}</Pill>}
      </div>
      <p className={styles.hint}>{d.hint}</p>
      {kind === 'similarBusinesses' && <NoticeBox tone="amber">{d.unchecked}</NoticeBox>}
      {draft.newMessages && <NoticeBox tone="amber">{d.newMessages}</NoticeBox>}
      {draft.newerVersion && <NoticeBox tone="amber">{d.newerVersion}</NoticeBox>}

      <p className={styles.draftLabel}>{d.now}</p>
      {current && !blankOutput(current) ? (
        <div className={styles.languages}>
          {formGroups().map(({ lang, label }) => (
            <div key={lang} className={styles.language}>
              <h3>{label}</h3>
              {outputLines(current).map((text, index) => (
                <p key={index} lang={lang} className={styles.hint}>
                  {text[lang]}
                </p>
              ))}
            </div>
          ))}
        </div>
      ) : (
        <p className={styles.hint}>{d.nothingNow}</p>
      )}

      <p className={styles.draftLabel}>{d.draft}</p>
      {/* The editors' field ids are the page's own, so the draft's are kept apart. */}
      {editor({ draft: content, errors, shown: true, change: setContent, idPrefix: 'draft-' })}

      <Basis basis={draft} sources={draft.sources} />

      {problem && (
        <div role="alert">
          <NoticeBox tone="amber">{problem}</NoticeBox>
        </div>
      )}
      <div className={styles.actions}>
        <Button
          variant="primary"
          icon="check"
          disabled={busy || sent || empty || Object.keys(errors).length > 0}
          onClick={() =>
            void act(() => store.approveOutputDraft(projectId, draft.id, cleanOutput(kind, content) as never), onApproved)
          }
        >
          {d.approve}
        </Button>
        <Button
          variant="quiet"
          icon="close"
          disabled={busy || sent}
          onClick={() => void act(() => store.rejectOutputDraft(projectId, draft.id))}
        >
          {d.reject}
        </Button>
      </div>
    </div>
  )
}
