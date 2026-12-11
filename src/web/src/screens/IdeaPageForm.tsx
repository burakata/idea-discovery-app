import { useEffect, useState, type ReactNode } from 'react'
import { Navigate, useParams } from 'react-router-dom'
import { ApiError, type ConsultantErrorKey } from '../api/client'
import { Page, PageTitle } from '../components/AppShell'
import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { Select, TextInput } from '../components/Field'
import type { Lang } from '../languages'
import { emptyBilingual, type Bilingual } from '../projects/types'
import type {
  JobFlowContent,
  OutputContents,
  OutputKind,
  SavedOutput,
  SimilarBusinessesContent,
} from '../state/context'
import {
  cleanOutput,
  moved,
  OUTPUT_LIMITS,
  STEP_ICONS,
  validateOutput,
  type OutputError,
  type OutputErrors,
} from '../state/outputRules'
import { roomPath } from '../state/roomRules'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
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
}

interface EditorProps<K extends OutputKind> {
  draft: OutputContents[K]
  errors: OutputErrors
  shown: boolean
  change: (draft: OutputContents[K]) => void
}

// Burak types what the idea page shows: the job flow and the similar businesses. Each is saved on
// its own, and each save is a new version that owners see at once.
export default function IdeaPageForm() {
  const { projectId = '' } = useParams()
  const { getProject } = useStore()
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
        <OutputSection projectId={projectId} kind="jobFlow" title={t.flowTitle} hint={t.flowHint} limits={flowLimits}>
          {(props) => <JobFlowEditor {...props} />}
        </OutputSection>
        <OutputSection
          projectId={projectId}
          kind="similarBusinesses"
          title={t.similarTitle}
          hint={t.similarHint}
          limits={similarLimits}
        >
          {(props) => <SimilarEditor {...props} />}
        </OutputSection>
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

interface SectionProps<K extends OutputKind> {
  projectId: string
  kind: K
  title: string
  hint: string
  limits: string
  children: (props: EditorProps<K>) => ReactNode
}

function OutputSection<K extends OutputKind>({ projectId, kind, title, hint, limits, children }: SectionProps<K>) {
  const { getOutput, saveOutput } = useStore()
  const [saved, setSaved] = useState<SavedOutput<K> | null>(null)
  const [draft, setDraft] = useState<OutputContents[K] | null>(null)
  const [shown, setShown] = useState(false)
  const [busy, setBusy] = useState(false)
  const [result, setResult] = useState<'saved' | 'unchanged' | 'fixFirst' | null>(null)
  const [failure, setFailure] = useState<ConsultantErrorKey | null>(null)
  const [gone, setGone] = useState(false)

  useEffect(() => {
    let current = true
    getOutput(projectId, kind).then(
      (output) => {
        if (!current) return
        setSaved(output)
        setDraft(output?.content ?? emptyContent[kind]())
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
  }, [projectId, kind])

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
            {result ? t[result] : ''}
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
  onChange,
}: {
  id: string
  label: string
  value: string
  error: string | null
  hint?: string
  onChange: (value: string) => void
}) {
  const note = error ?? hint
  return (
    <div className={styles.language}>
      <label htmlFor={id}>{label}</label>
      <TextInput
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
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

function JobFlowEditor({ draft, errors, shown, change }: EditorProps<'jobFlow'>) {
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
                  id={`step-${index}-who-${lang}`}
                  label={t.who}
                  value={step.who[lang]}
                  error={shown ? errorText(errors[`step.${index}.who.${lang}`]) : null}
                  hint={step.unknown ? t.unknownHint : undefined}
                  onChange={(value) => update(index, { who: withLang(step.who, lang, value) })}
                />
                <LineField
                  id={`step-${index}-what-${lang}`}
                  label={t.what}
                  value={step.what[lang]}
                  error={shown ? errorText(errors[`step.${index}.what.${lang}`]) : null}
                  onChange={(value) => update(index, { what: withLang(step.what, lang, value) })}
                />
              </div>
            ))}
            </div>
            <div className={styles.language}>
              <label htmlFor={`step-${index}-icon`}>{t.icon}</label>
              <Select
                id={`step-${index}-icon`}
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

function SimilarEditor({ draft, errors, shown, change }: EditorProps<'similarBusinesses'>) {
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
                  id={`card-${index}-how-${lang}`}
                  label={t.how}
                  value={card.how[lang]}
                  error={shown ? errorText(errors[`card.${index}.how.${lang}`]) : null}
                  onChange={(value) => update(index, { how: withLang(card.how, lang, value) })}
                />
                <LineField
                  id={`card-${index}-label-${lang}`}
                  label={t.label}
                  value={card.label[lang]}
                  error={shown ? errorText(errors[`card.${index}.label.${lang}`]) : null}
                  onChange={(value) => update(index, { label: withLang(card.label, lang, value) })}
                />
              </div>
            ))}
            </div>
            <LineField
              id={`card-${index}-url`}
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
