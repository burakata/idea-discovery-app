import { useEffect, useState, type ReactNode } from 'react'
import { Navigate, useParams } from 'react-router-dom'
import { ApiError, type ConsultantErrorKey } from '../api/client'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { Select, TextArea, TextInput } from '../components/Field'
import type { Lang } from '../languages'
import { emptyBilingual, type Bilingual } from '../projects/types'
import type {
  ConversationSummary,
  JobFlowContent,
  OutputContents,
  OutputKind,
  SavedOutput,
  SimilarBusinessesContent,
} from '../state/context'
import {
  cleanOutput,
  guideChoices,
  moved,
  OUTPUT_LIMITS,
  STEP_ICONS,
  validateOutput,
  type OutputError,
  type OutputErrors,
} from '../state/outputRules'
import { roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { DEMO_POLL_MS } from '../state/conversationFeed'
import { useDraftFeed, type DraftsView } from '../state/useDraftFeed'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { DraftWithAi } from './OutputDraftPanel'
import { formGroups } from './projectFormRules'
import { formatDate } from './summaryRules'
import styles from './IdeaPageForm.module.css'

const t = c.ideaPage

// The number in each refusal's text: its limit.
const limitOf: Partial<Record<OutputError, number>> = {
  tooManySteps: OUTPUT_LIMITS.steps,
  tooManyCards: OUTPUT_LIMITS.cards,
  whoTooLong: OUTPUT_LIMITS.who,
  whatTooLong: OUTPUT_LIMITS.what,
  labelTooLong: OUTPUT_LIMITS.label,
  howTooLong: OUTPUT_LIMITS.how,
  textTooLong: OUTPUT_LIMITS.snapshot,
  topicTooLong: OUTPUT_LIMITS.topic,
  questionTooLong: OUTPUT_LIMITS.question,
  tooManyQuestions: OUTPUT_LIMITS.questions,
}

const errorText = (error: OutputError | undefined) =>
  error === undefined ? null : fill(t[error], { max: String(limitOf[error] ?? '') })

const iconLabels: Record<(typeof STEP_ICONS)[number], string> = {
  people: t.iconPeople,
  discussion: t.iconDiscussion,
  send: t.iconSend,
  check: t.iconCheck,
}

const emptyContent: { [K in OutputKind]: () => OutputContents[K] } = {
  jobFlow: () => ({ steps: [] }),
  similarBusinesses: () => ({ cards: [] }),
  ideaSnapshot: () => ({ text: emptyBilingual() }),
  // No conversation yet: the editor picks the first one it offers.
  nextGuide: () => ({ conversationNumber: 0, topic: emptyBilingual(), questions: [] }),
}

export interface EditorProps<K extends OutputKind> {
  draft: OutputContents[K]
  errors: OutputErrors
  shown: boolean
  change: (draft: OutputContents[K]) => void
  // Set where a second copy of the editor is on the page (the AI's draft).
  idPrefix?: string
}

// Burak types what the idea page shows (the job flow, the similar businesses, the idea snapshot)
// and what the next conversation is about. Each is saved on its own, and each save is a new version
// that owners see at once.
export default function IdeaPageForm() {
  const { projectId = '' } = useParams()
  const store = useStore()
  const { getProject } = store
  const drafts = useDraftFeed(projectId, true, store, __DEMO__ ? DEMO_POLL_MS : undefined)
  const { pick } = useT()
  // Which project this is for, as the People screen says it. A failed read leaves the line out: the
  // sections below say what is wrong with their own reads.
  const [title, setTitle] = useState<{ id: string; text: Bilingual } | null>(null)
  useEffect(() => {
    let current = true
    getProject(projectId).then(
      (project) => current && setTitle({ id: projectId, text: project.title }),
      () => {},
    )
    return () => {
      current = false
    }
    // Loaded once per project: the store's functions change identity as the demo state changes.
  }, [projectId])
  return (
    <Page narrow>
      <PageTitle
        title={t.title}
        sub={title?.id === projectId ? `${pick(title.text).text} · ${t.sub}` : t.sub}
        aside={
          <div className={styles.titleActions}>
            <Button variant="quiet" icon="back" to="/">
              {t.back}
            </Button>
            <Button icon="idea" to={roomPath(projectId)}>
              {t.openRoom}
            </Button>
          </div>
        }
      />
      <div className={styles.form}>
        <OutputSection
          projectId={projectId}
          kind="jobFlow"
          title={t.flowTitle}
          hint={t.flowHint}
          limits={flowLimits}
          assist={(saved, reload) => (
            <DraftWithAi
              projectId={projectId}
              kind="jobFlow"
              saved={saved}
              drafts={drafts}
              onApproved={reload}
              editor={(props) => <JobFlowEditor {...props} />}
            />
          )}
        >
          {(props) => <JobFlowEditor {...props} />}
        </OutputSection>
        <OutputSection
          projectId={projectId}
          kind="similarBusinesses"
          title={t.similarTitle}
          hint={t.similarHint}
          limits={similarLimits}
          assist={(saved, reload) => (
            <DraftWithAi
              projectId={projectId}
              kind="similarBusinesses"
              saved={saved}
              drafts={drafts}
              onApproved={reload}
              editor={(props) => <SimilarEditor {...props} />}
            />
          )}
        >
          {(props) => <SimilarEditor {...props} />}
        </OutputSection>
        <OutputSection
          projectId={projectId}
          kind="ideaSnapshot"
          title={t.snapshotTitle}
          hint={t.snapshotHint}
          limits={fill(t.snapshotLimits, { max: String(OUTPUT_LIMITS.snapshot) })}
          assist={(saved, reload) => (
            <DraftWithAi
              projectId={projectId}
              kind="ideaSnapshot"
              saved={saved}
              drafts={drafts}
              onApproved={reload}
              editor={(props) => <SnapshotEditor {...props} />}
            />
          )}
        >
          {(props) => <SnapshotEditor {...props} />}
        </OutputSection>
        <GuideSection key={projectId} projectId={projectId} drafts={drafts} />
      </div>
    </Page>
  )
}

const flowLimits = fill(t.flowLimits, {
  steps: String(OUTPUT_LIMITS.steps),
  who: String(OUTPUT_LIMITS.who),
  what: String(OUTPUT_LIMITS.what),
})
const similarLimits = fill(t.similarLimits, {
  cards: String(OUTPUT_LIMITS.cards),
  how: String(OUTPUT_LIMITS.how),
  label: String(OUTPUT_LIMITS.label),
})

const guideLimits = fill(t.nextLimits, {
  topic: String(OUTPUT_LIMITS.topic),
  questions: String(OUTPUT_LIMITS.questions),
  question: String(OUTPUT_LIMITS.question),
})

interface SectionProps<K extends OutputKind> {
  projectId: string
  kind: K
  title: string
  hint: string
  limits: string
  // The next guide only: whose guide is read and saved, and the choice of it.
  conversation?: number
  choice?: (busy: boolean) => ReactNode
  // The outputs the AI drafts: its button and the draft that waits. `reload` is called
  // after Burak approves one, so the version shown is read again.
  assist?: (saved: SavedOutput<K> | null, reload: () => void) => ReactNode
  children: (props: EditorProps<K>) => ReactNode
}

function OutputSection<K extends OutputKind>({
  projectId,
  kind,
  title,
  hint,
  limits,
  conversation,
  choice,
  assist,
  children,
}: SectionProps<K>) {
  const { getOutput, saveOutput } = useStore()
  const [saved, setSaved] = useState<SavedOutput<K> | null>(null)
  const [draft, setDraft] = useState<OutputContents[K] | null>(null)
  const [shown, setShown] = useState(false)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<'saved' | 'unchanged' | 'fixFirst' | null>(null)
  const [failure, setFailure] = useState<ConsultantErrorKey | null>(null)
  const [gone, setGone] = useState(false)
  const [reloads, setReloads] = useState(0)

  useEffect(() => {
    let current = true
    // Another conversation's guide starts from what is saved for it: typed text is not carried over.
    setSaved(null)
    setDraft(null)
    setShown(false)
    setResult(null)
    setFailure(null)
    getOutput(projectId, kind, conversation).then(
      (output) => {
        if (!current) return
        setSaved(output)
        const empty = emptyContent[kind]()
        setDraft(
          output?.content ?? (conversation === undefined ? empty : { ...empty, conversationNumber: conversation }),
        )
      },
      (error: unknown) => {
        if (!current) return
        if (error instanceof ApiError && error.status === 404) setGone(true)
        else setFailure(error instanceof ApiError ? error.consultantKey : 'generic')
      },
    )
    return () => {
      current = false
    }
    // Loaded once per project: the store's functions change identity as the demo state changes.
  }, [projectId, kind, conversation, reloads])

  if (gone) return <Navigate to="/" replace />

  const errors = draft ? validateOutput(kind, draft) : {}

  const change = (next: OutputContents[K]) => {
    setDraft(next)
    setResult(null)
    setFailure(null)
  }

  const submit = async () => {
    if (!draft || busy) return
    setShown(true)
    if (Object.keys(errors).length > 0) {
      setResult('fixFirst')
      return
    }
    setBusy(true)
    setFailure(null)
    setResult(null)
    try {
      const output = await saveOutput(projectId, kind, cleanOutput(kind, draft))
      setResult(output.number === saved?.number ? 'unchanged' : 'saved')
      setSaved(output)
      setDraft(output.content)
      setShown(false)
    } catch (error) {
      setFailure(error instanceof ApiError ? error.consultantKey : 'generic')
    } finally {
      setBusy(false)
    }
  }

  const headingId = `idea-page-${kind}`
  return (
    <section className={styles.group} aria-labelledby={headingId}>
      <h2 id={headingId} className={styles.groupTitle}>
        {title}
      </h2>
      <p className={styles.hint}>{hint}</p>
      <p className={styles.hint}>{limits}</p>
      {choice?.(busy)}
      {assist?.(saved, () => setReloads((count) => count + 1))}
      {!draft && !failure && <p role="status">{t.loading}</p>}
      {failure && !draft && <NoticeBox tone="amber">{c.errors[failure]}</NoticeBox>}
      {draft && (
        <>
          <p className={styles.version}>
            {saved
              ? fill(t.version, { number: String(saved.number), date: formatDate(saved.createdAt, 'en') })
              : t.notSaved}
          </p>
          {children({ draft, errors, shown, change })}
          {failure && (
            <div role="alert">
              <NoticeBox tone="amber">{c.errors[failure]}</NoticeBox>
            </div>
          )}
          <p role="status" className={result === 'fixFirst' ? styles.error : styles.hint}>
            {result ? t[result === 'saved' && kind === 'nextGuide' ? 'savedGuide' : result] : ''}
          </p>
          <div className={styles.actions}>
            <Button variant="primary" disabled={busy} onClick={submit}>
              {busy ? t.saving : t.save}
            </Button>
          </div>
        </>
      )}
    </section>
  )
}

// One field of one language, with its refusal or its hint beneath.
function LineField({
  id,
  label,
  value,
  error,
  hint,
  long,
  onChange,
}: {
  id: string
  label: string
  value: string
  error: string | null
  hint?: string
  // A taller box for a paragraph or a question; it is still one line of text.
  long?: boolean
  onChange: (value: string) => void
}) {
  const note = error ?? hint
  const Field = (long ? TextArea : TextInput) as typeof TextArea
  return (
    <div className={styles.language}>
      <label htmlFor={id}>{label}</label>
      <Field
        id={id}
        value={value}
        rows={long ? 4 : undefined}
        // The API takes no line breaks, so a typed or pasted one becomes a space.
        onChange={(event) => onChange(event.target.value.replace(/[\r\n]+/g, ' '))}
        aria-invalid={error ? true : undefined}
        aria-describedby={note ? `${id}-note` : undefined}
      />
      {note && (
        <p id={`${id}-note`} className={error ? styles.error : styles.hint}>
          {note}
        </p>
      )}
    </div>
  )
}

// The buttons that change a list: all reachable by keyboard, each at least 44px tall.
function ListButtons({
  index,
  count,
  names,
  onMove,
  onRemove,
}: {
  index: number
  count: number
  names: { up: string; down: string; remove: string }
  onMove: (by: -1 | 1) => void
  onRemove: () => void
}) {
  return (
    <div className={styles.actions}>
      <Button variant="secondary" disabled={index === 0} onClick={() => onMove(-1)} aria-label={names.up}>
        {t.moveUp}
      </Button>
      <Button variant="secondary" disabled={index === count - 1} onClick={() => onMove(1)} aria-label={names.down}>
        {t.moveDown}
      </Button>
      <Button variant="quiet" icon="remove" onClick={onRemove} aria-label={names.remove}>
        {t.remove}
      </Button>
    </div>
  )
}

const withLang = (text: Record<Lang, string>, lang: Lang, value: string) => ({ ...text, [lang]: value })

function JobFlowEditor({ draft, errors, shown, change, idPrefix = '' }: EditorProps<'jobFlow'>) {
  const update = (index: number, step: Partial<JobFlowContent['steps'][number]>) =>
    change({ steps: draft.steps.map((entry, i) => (i === index ? { ...entry, ...step } : entry)) })
  return (
    <>
      {draft.steps.length === 0 && <p className={styles.hint}>{t.flowEmpty}</p>}
      {draft.steps.map((step, index) => {
        const number = String(index + 1)
        return (
          <fieldset key={index} className={styles.item}>
            <legend>{fill(t.stepTitle, { number })}</legend>
            <div className={styles.languages}>
            {formGroups().map(({ lang, label }) => (
              <div key={lang} className={styles.language}>
                <h3>{label}</h3>
                <LineField
                  id={`${idPrefix}step-${index}-who-${lang}`}
                  label={t.who}
                  value={step.who[lang]}
                  error={shown ? errorText(errors[`step.${index}.who.${lang}`]) : null}
                  hint={step.unknown ? t.unknownHint : undefined}
                  onChange={(value) => update(index, { who: withLang(step.who, lang, value) })}
                />
                <LineField
                  id={`${idPrefix}step-${index}-what-${lang}`}
                  label={t.what}
                  value={step.what[lang]}
                  error={shown ? errorText(errors[`step.${index}.what.${lang}`]) : null}
                  onChange={(value) => update(index, { what: withLang(step.what, lang, value) })}
                />
              </div>
            ))}
            </div>
            <div className={styles.language}>
              <label htmlFor={`${idPrefix}step-${index}-icon`}>{t.icon}</label>
              <Select
                id={`${idPrefix}step-${index}-icon`}
                value={step.icon}
                onChange={(event) => update(index, { icon: event.target.value as typeof step.icon })}
              >
                {STEP_ICONS.map((icon) => (
                  <option key={icon} value={icon}>
                    {iconLabels[icon]}
                  </option>
                ))}
              </Select>
            </div>
            <label className={styles.check}>
              <input
                type="checkbox"
                checked={step.unknown}
                onChange={(event) => update(index, { unknown: event.target.checked })}
              />
              {t.unknown}
            </label>
            <ListButtons
              index={index}
              count={draft.steps.length}
              names={{
                up: fill(t.moveStepUp, { number }),
                down: fill(t.moveStepDown, { number }),
                remove: fill(t.removeStep, { number }),
              }}
              onMove={(by) => change({ steps: moved(draft.steps, index, by) })}
              onRemove={() => change({ steps: draft.steps.filter((_, i) => i !== index) })}
            />
          </fieldset>
        )
      })}
      {errors.steps && <p className={styles.error}>{errorText(errors.steps)}</p>}
      <div className={styles.actions}>
        <Button
          variant="secondary"
          icon="add"
          disabled={draft.steps.length >= OUTPUT_LIMITS.steps}
          onClick={() =>
            change({
              steps: [
                ...draft.steps,
                { who: emptyBilingual(), what: emptyBilingual(), unknown: false, icon: 'people' },
              ],
            })
          }
        >
          {t.addStep}
        </Button>
      </div>
    </>
  )
}

function SimilarEditor({ draft, errors, shown, change, idPrefix = '' }: EditorProps<'similarBusinesses'>) {
  const update = (index: number, card: Partial<SimilarBusinessesContent['cards'][number]>) =>
    change({ cards: draft.cards.map((entry, i) => (i === index ? { ...entry, ...card } : entry)) })
  return (
    <>
      {draft.cards.length === 0 && <p className={styles.hint}>{t.similarEmpty}</p>}
      {draft.cards.map((card, index) => {
        const number = String(index + 1)
        return (
          <fieldset key={index} className={styles.item}>
            <legend>{fill(t.cardTitle, { number })}</legend>
            <div className={styles.languages}>
            {formGroups().map(({ lang, label }) => (
              <div key={lang} className={styles.language}>
                <h3>{label}</h3>
                <LineField
                  id={`${idPrefix}card-${index}-how-${lang}`}
                  label={t.how}
                  value={card.how[lang]}
                  error={shown ? errorText(errors[`card.${index}.how.${lang}`]) : null}
                  onChange={(value) => update(index, { how: withLang(card.how, lang, value) })}
                />
                <LineField
                  id={`${idPrefix}card-${index}-label-${lang}`}
                  label={t.label}
                  value={card.label[lang]}
                  error={shown ? errorText(errors[`card.${index}.label.${lang}`]) : null}
                  onChange={(value) => update(index, { label: withLang(card.label, lang, value) })}
                />
              </div>
            ))}
            </div>
            <LineField
              id={`${idPrefix}card-${index}-url`}
              label={t.url}
              value={card.url ?? ''}
              error={shown ? errorText(errors[`card.${index}.url`]) : null}
              hint={t.urlHint}
              onChange={(value) => update(index, { url: value })}
            />
            <ListButtons
              index={index}
              count={draft.cards.length}
              names={{
                up: fill(t.moveCardUp, { number }),
                down: fill(t.moveCardDown, { number }),
                remove: fill(t.removeCard, { number }),
              }}
              onMove={(by) => change({ cards: moved(draft.cards, index, by) })}
              onRemove={() => change({ cards: draft.cards.filter((_, i) => i !== index) })}
            />
          </fieldset>
        )
      })}
      {errors.cards && <p className={styles.error}>{errorText(errors.cards)}</p>}
      <div className={styles.actions}>
        <Button
          variant="secondary"
          icon="add"
          disabled={draft.cards.length >= OUTPUT_LIMITS.cards}
          onClick={() =>
            change({ cards: [...draft.cards, { label: emptyBilingual(), how: emptyBilingual() }] })
          }
        >
          {t.addCard}
        </Button>
      </div>
    </>
  )
}

function SnapshotEditor({ draft, errors, shown, change, idPrefix = '' }: EditorProps<'ideaSnapshot'>) {
  return (
    <div className={styles.languages}>
      {formGroups().map(({ lang, label }) => (
        <div key={lang} className={styles.language}>
          <h3>{label}</h3>
          <LineField
            id={`${idPrefix}snapshot-${lang}`}
            label={t.snapshotText}
            long
            value={draft.text[lang]}
            error={shown ? errorText(errors[`text.${lang}`]) : null}
            onChange={(value) => change({ text: withLang(draft.text, lang, value) })}
          />
        </div>
      ))}
    </div>
  )
}

// The next guide is kept per conversation, so choosing one loads what is saved for it.
function GuideSection({ projectId, drafts }: { projectId: string; drafts: DraftsView | null }) {
  const { listConversations } = useStore()
  const [conversations, setConversations] = useState<ConversationSummary[] | null>(null)
  const [failure, setFailure] = useState<ConsultantErrorKey | null>(null)
  const [picked, setPicked] = useState<number | null>(null)
  useEffect(() => {
    let current = true
    listConversations(projectId).then(
      (list) => current && setConversations(list),
      (error: unknown) => current && setFailure(error instanceof ApiError ? error.consultantKey : 'generic'),
    )
    return () => {
      current = false
    }
    // Loaded once per project: the store's functions change identity as the demo state changes.
  }, [projectId])

  // A draft written for a conversation that has finished since stays reachable, to be rejected.
  const open = conversations ? guideChoices(conversations) : []
  const waiting = (drafts?.outputDrafts ?? []).flatMap((draft) =>
    draft.conversationNumber === null ? [] : [draft.conversationNumber],
  )
  const past = waiting.filter((n) => !open.some((choice) => choice.number === n))
  const choices = [...open.map((choice) => ({ ...choice, past: false })), ...past.map((n) => ({ number: n, active: false, past: true }))]
  // The conversation with a draft is shown first, so the queue's link lands on it.
  const number = choices.find((choice) => choice.number === (picked ?? waiting[0]))?.number ?? choices[0]?.number
  // Stays on that conversation once the draft is decided.
  useEffect(() => {
    if (picked === null && conversations && waiting[0] !== undefined) setPicked(waiting[0])
  }, [picked, conversations, waiting[0]])
  // Until the conversations are in, nothing is read: which guide is not yet known.
  if (number === undefined) {
    return failure ? (
      <NoticeBox tone="amber">{c.errors[failure]}</NoticeBox>
    ) : (
      <p role="status">{t.loading}</p>
    )
  }

  return (
    <OutputSection
      projectId={projectId}
      kind="nextGuide"
      title={t.nextTitle}
      hint={t.nextHint}
      limits={guideLimits}
      conversation={number}
      assist={(saved, reload) => (
        <DraftWithAi
          key={number}
          projectId={projectId}
          kind="nextGuide"
          conversation={number}
          saved={saved}
          drafts={drafts}
          onApproved={reload}
          editor={(props) => <GuideEditor {...props} />}
        />
      )}
      choice={(busy) => (
        <div className={styles.language}>
          <label htmlFor="guide-conversation">{t.nextFor}</label>
          <Select
            id="guide-conversation"
            value={number}
            disabled={busy}
            onChange={(event) => setPicked(Number(event.target.value))}
          >
            {choices.map((choice) => (
              <option key={choice.number} value={choice.number}>
                {fill(choice.past ? c.outputDrafts.pastConversation : choice.active ? t.nextActive : t.nextUpcoming, {
                  number: String(choice.number),
                })}
              </option>
            ))}
          </Select>
        </div>
      )}
    >
      {(props) => <GuideEditor {...props} />}
    </OutputSection>
  )
}

function GuideEditor({ draft, errors, shown, change, idPrefix = '' }: EditorProps<'nextGuide'>) {
  return (
    <>
      <div className={styles.languages}>
        {formGroups().map(({ lang, label }) => (
          <div key={lang} className={styles.language}>
            <h3>{label}</h3>
            <LineField
              id={`${idPrefix}topic-${lang}`}
              label={t.topic}
              value={draft.topic[lang]}
              error={shown ? errorText(errors[`topic.${lang}`]) : null}
              onChange={(value) => change({ ...draft, topic: withLang(draft.topic, lang, value) })}
            />
          </div>
        ))}
      </div>
      {draft.questions.map((question, index) => {
        const number = String(index + 1)
        return (
          <fieldset key={index} className={styles.item}>
            <legend>{fill(t.question, { number })}</legend>
            <div className={styles.languages}>
              {formGroups().map(({ lang, label }) => (
                <div key={lang} className={styles.language}>
                  <LineField
                    id={`${idPrefix}question-${index}-${lang}`}
                    label={label}
                    long
                    value={question[lang]}
                    error={shown ? errorText(errors[`question.${index}.${lang}`]) : null}
                    onChange={(value) =>
                      change({
                        ...draft,
                        questions: draft.questions.map((entry, i) =>
                          i === index ? withLang(entry, lang, value) : entry,
                        ),
                      })
                    }
                  />
                </div>
              ))}
            </div>
            <div className={styles.actions}>
              <Button
                variant="quiet"
                icon="remove"
                aria-label={fill(t.removeQuestion, { number })}
                onClick={() => change({ ...draft, questions: draft.questions.filter((_, i) => i !== index) })}
              >
                {t.remove}
              </Button>
            </div>
          </fieldset>
        )
      })}
      {errors.questions && <p className={styles.error}>{errorText(errors.questions)}</p>}
      <div className={styles.actions}>
        <Button
          variant="secondary"
          icon="add"
          disabled={draft.questions.length >= OUTPUT_LIMITS.questions}
          onClick={() => change({ ...draft, questions: [...draft.questions, emptyBilingual()] })}
        >
          {t.addQuestion}
        </Button>
      </div>
    </>
  )
}
