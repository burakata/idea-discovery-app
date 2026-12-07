import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { Select, TextArea } from '../components/Field'
import { MAX_SUMMARY_TEXT } from '../api/summary'
import type { SummaryPerson, SummarySource } from '../state/context'
import { fill } from '../strings'
import { consultant as c } from '../strings/consultant'
import { formProblem, SOURCES, textFields, type StatementForm } from './summaryRules'
import styles from './Summary.module.css'

const s = c.summary

const sourceLabels: Record<SummarySource, string> = {
  discussion: s.sourceDiscussion,
  inPerson: s.sourceInPerson,
  onPaper: s.sourceOnPaper,
}

interface Props {
  // Used to make the field ids unique when more than one form is on the page.
  id: string
  title: string
  form: StatementForm
  onChange: (form: StatementForm) => void
  // The owners Burak may name.
  people: SummaryPerson[]
  // On an edit of an early or open statement it can become the other kind.
  canChangeKind: boolean
  // On an edit: what editing means for this statement.
  notes?: string[]
  submitLabel: string
  busy: boolean
  error: string | null
  onSubmit: () => void
  onCancel: () => void
}

// Burak's add and edit form: one text box per language, both required. Never named for a
// language: the boxes come from languages.ts.
export function SummaryForm({
  id,
  title,
  form,
  onChange,
  people,
  canChangeKind,
  notes = [],
  submitLabel,
  busy,
  error,
  onSubmit,
  onCancel,
}: Props) {
  const problem = formProblem(form)
  const toggle = (personId: string) =>
    onChange({
      ...form,
      saidBy: form.saidBy.includes(personId)
        ? form.saidBy.filter((entry) => entry !== personId)
        : [...form.saidBy, personId],
    })

  return (
    <form
      className={styles.form}
      onSubmit={(event) => {
        event.preventDefault()
        if (!problem && !busy) onSubmit()
      }}
    >
      <h3 className={styles.formTitle}>{title}</h3>
      <p className={styles.hint}>{fill(s.textHint, { max: String(MAX_SUMMARY_TEXT) })}</p>
      {textFields().map(({ lang, label }) => (
        <div key={lang} className={styles.field}>
          <label htmlFor={`${id}-${lang}`}>{fill(s.textIn, { language: label })}</label>
          <TextArea
            id={`${id}-${lang}`}
            lang={lang}
            value={form.text[lang]}
            maxLength={MAX_SUMMARY_TEXT}
            onChange={(event) => onChange({ ...form, text: { ...form.text, [lang]: event.target.value } })}
          />
        </div>
      ))}
      {canChangeKind && (
        <div className={styles.field}>
          <label htmlFor={`${id}-kind`}>{s.kindLabel}</label>
          <Select
            id={`${id}-kind`}
            value={form.group}
            onChange={(event) => onChange({ ...form, group: event.target.value === 'open' ? 'open' : 'early' })}
          >
            <option value="early">{s.kindEarly}</option>
            <option value="open">{s.kindOpen}</option>
          </Select>
        </div>
      )}
      <div className={styles.field}>
        <label htmlFor={`${id}-source`}>{s.sourceLabel}</label>
        <Select
          id={`${id}-source`}
          value={form.source}
          onChange={(event) => onChange({ ...form, source: event.target.value as SummarySource })}
        >
          {SOURCES.map((source) => (
            <option key={source} value={source}>
              {sourceLabels[source]}
            </option>
          ))}
        </Select>
      </div>
      <fieldset className={styles.people}>
        <legend>{s.saidByLabel}</legend>
        {people.length === 0 && <p className={styles.hint}>{s.saidByNone}</p>}
        {people.map((person) => (
          <label key={person.id} className={styles.person}>
            <input type="checkbox" checked={form.saidBy.includes(person.id)} onChange={() => toggle(person.id)} />
            <span>
              {person.name}
              {person.left && ` (${s.leftNote})`}
            </span>
          </label>
        ))}
      </fieldset>
      {notes.map((note) => (
        <p key={note} className={styles.hint}>
          {note}
        </p>
      ))}
      {error && (
        <div role="alert">
          <NoticeBox tone="amber">{error}</NoticeBox>
        </div>
      )}
      <div className={styles.formActions}>
        <Button variant="primary" size="sm" type="submit" disabled={problem !== null || busy}>
          {submitLabel}
        </Button>
        <Button variant="quiet" size="sm" onClick={onCancel}>
          {s.cancel}
        </Button>
      </div>
    </form>
  )
}
