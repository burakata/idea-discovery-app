import { useEffect, useRef, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { ApiError, type ConsultantErrorKey } from '../api/client'
import { Button } from '../components/Button'
import { NoticeBox } from '../components/Card'
import { TextArea } from '../components/Field'
import { TranslationLine } from '../components/MessageBubble'
import { StatementCard, type ReactionView } from '../components/StatementCard'
import type { Room, SummaryKind, SummaryStatement } from '../state/context'
import { useStore } from '../state/store'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { MAX_SUMMARY_TEXT } from '../api/summary'
import { ConfirmDialog } from './PeopleDialogs'
import { SourceList } from './SourceList'
import { SummaryForm } from './SummaryForm'
import { SummaryView } from './SummaryView'
import { useSharedSummary } from './useSharedSummary'
import {
  exportText,
  formatDate,
  formOf,
  metaLine,
  namable,
  newForm,
  ownerCanReact,
  ownerErrorKey,
  currentReactionOf,
  toInput,
  type StatementForm,
} from './summaryRules'
import styles from './Summary.module.css'

// What is open on the page: one form or box at a time.
type Open =
  | { kind: 'add'; group: 'early' | 'open' }
  | { kind: 'edit'; id: string }
  | { kind: 'correct'; id: string; version: number }

// The shared summary, the same screen in both builds. It reads and changes statements only
// through the store; the server (or the demo's copy of its rules) decides who may do what.
// A new viewer (the demo's "View as") starts it afresh.
export default function Summary() {
  const room = useOutletContext<Room>()
  const { me } = useStore()
  return <SummaryScreen key={`${room.id}-${me?.id ?? ''}`} room={room} />
}

function SummaryScreen({ room }: { room: Room }) {
  const store = useStore()
  const { me } = store
  const { t, lang } = useT()
  const isConsultant = me?.isConsultant === true

  // The demo's store changes identity as it changes, so calls go through the newest one.
  const latest = useRef(store)
  latest.current = store

  const [open, setOpen] = useState<Open | null>(null)
  const [form, setForm] = useState<StatementForm>(newForm('early'))
  const [correction, setCorrection] = useState('')
  const [unsent, setUnsent] = useState<string | null>(null)
  const [removing, setRemoving] = useState<SummaryStatement | null>(null)
  const [busy, setBusy] = useState(false)
  const { statements, failed, reload } = useSharedSummary(room.id, 'summary', !!open || !!removing || busy)
  // Where the last refusal belongs: a statement's id, or the add form's.
  const [problem, setProblem] = useState<{ at: string; text: string } | null>(null)
  const [removeError, setRemoveError] = useState<ConsultantErrorKey | null>(null)

  // The consultant may have removed the card while the owner was writing. Keep a copy
  // outside the list and release the editor so translation reads can resume.
  useEffect(() => {
    if (open?.kind !== 'correct' || !statements || statements.some((row) => row.id === open.id)) return
    setUnsent(correction)
    setOpen(null)
    setCorrection('')
    setProblem(null)
  }, [open, statements, correction])

  const close = () => {
    setOpen(null)
    setCorrection('')
    setProblem(null)
  }

  const describe = (failure: unknown) =>
    isConsultant
      ? c.errors[failure instanceof ApiError ? failure.consultantKey : 'generic']
      : t.errors[ownerErrorKey(failure)]

  // One action at a time. A form closes when it worked; either way the summary is read again.
  const act = async (at: string, run: () => Promise<unknown>) => {
    if (busy) return
    setBusy(true)
    setProblem(null)
    let changed = false
    try {
      await run()
      close()
    } catch (failure) {
      changed = failure instanceof ApiError && failure.code === 'statement_changed'
      setProblem({ at, text: describe(failure) })
    }
    const rows = await reload()
    // After a stale answer keep the correction for the owner to reconsider against the refreshed
    // wording. Nothing is resent until they explicitly send it again.
    const refreshed = changed && rows?.find((statement) => statement.id === at)
    if (refreshed) {
      setOpen((current) =>
        current?.kind === 'correct' && current.id === at ? { ...current, version: refreshed.version } : current,
      )
    }
    setBusy(false)
  }

  const react = (statement: SummaryStatement, kind: SummaryKind) => {
    const mine = currentReactionOf(statement, me?.id)
    if (mine?.kind === kind) {
      // Pressing the same answer again takes it back.
      void act(statement.id, () => latest.current.clearReaction(room.id, statement.id, statement.version))
    } else if (kind === 'notRight') {
      setProblem(null)
      setCorrection(mine?.correction?.text ?? '')
      setOpen({ kind: 'correct', id: statement.id, version: statement.version })
    } else {
      void act(statement.id, () => latest.current.reactToStatement(room.id, statement.id, statement.version, kind))
    }
  }

  const people = (statement?: SummaryStatement) => namable(room.members, statement?.saidBy ?? [])

  const renderStatement = (statement: SummaryStatement) => {
    const canReact = ownerCanReact(statement, isConsultant)
    const correcting = open?.kind === 'correct' && open.id === statement.id
    const here = correcting && !canReact ? t.errors.summaryClosed : problem?.at === statement.id ? problem.text : null

    if (open?.kind === 'edit' && open.id === statement.id) {
      const confirmed = statement.group === 'confirmed'
      return (
        <li key={statement.id}>
          <SummaryForm
            id={`edit-${statement.id}`}
            title={c.summary.editTitle}
            form={form}
            onChange={setForm}
            people={people(statement)}
            canChangeKind={!confirmed}
            notes={[
              ...(confirmed ? [c.summary.editConfirmedNote] : []),
              ...(statement.reactions.length > 0 ? [c.summary.editReactionsNote] : []),
            ]}
            submitLabel={c.summary.save}
            busy={busy}
            error={here}
            onSubmit={() =>
              void act(statement.id, () =>
                latest.current.editStatement(room.id, statement.id, toInput(form, confirmed)),
              )
            }
            onCancel={close}
          />
        </li>
      )
    }

    const mine = currentReactionOf(statement, me?.id)
    const reactions: ReactionView[] = statement.reactions.map((reaction) => ({
      key: reaction.person.id,
      name: reaction.person.name,
      kind: reaction.kind,
      label: reaction.kind === 'right' ? t.summary.right : t.summary.notRight,
      note: reaction.person.left ? t.discussion.left : undefined,
      // Shown as written, in the language it was written in.
      correction: reaction.correction && (
        <>
          <p lang={reaction.correction.language}>{reaction.correction.text}</p>
          {reaction.correction.translation && reaction.correction.language !== lang && (
            <TranslationLine label={t.discussion.translated} text={reaction.correction.translation} />
          )}
        </>
      ),
      earlier: reaction.earlierText ? { label: t.summary.earlier, text: reaction.earlierText[lang] } : undefined,
    }))
    const confirmation =
      statement.group === 'confirmed' && statement.confirmedAt
        ? fill(t.summary.confirmedBy, {
            name: statement.confirmedByName || t.roles.consultant,
            date: formatDate(statement.confirmedAt, lang),
          })
        : undefined

    return (
      <StatementCard
        key={statement.id}
        text={statement.text[lang]}
        meta={metaLine(statement, t)}
        needsReview={canReact && !mine ? t.summary.needsReview : undefined}
        status={statement.group === 'early' ? t.summary.awaiting : undefined}
        confirmation={confirmation}
        reactions={reactions}
        // Burak only: an owner's read carries no sources.
        sources={
          isConsultant && statement.sources && statement.sources.length > 0
            ? {
                label:
                  statement.sources.length === 1
                    ? c.summary.fromDiscussionOne
                    : fill(c.summary.fromDiscussionMany, { count: String(statement.sources.length) }),
                content: <SourceList sources={statement.sources} /> }
            : undefined
        }
      >
        {canReact && !correcting && (
          <>
            <Button
              size="sm"
              icon="check"
              tone="positive"
              aria-pressed={mine?.kind === 'right'}
              disabled={busy}
              onClick={() => react(statement, 'right')}
            >
              {t.summary.right}
            </Button>
            <Button
              size="sm"
              icon="close"
              tone="negative"
              aria-pressed={mine?.kind === 'notRight'}
              disabled={busy}
              onClick={() => react(statement, 'notRight')}
            >
              {t.summary.notRight}
            </Button>
          </>
        )}
        {mine && canReact && !correcting && (
          <p className={styles.takeBack}>
            {!failed && !here && <strong role="status">{t.summary.saved} </strong>}
            {t.summary.takeBack}
          </p>
        )}
        {correcting && (
          <div className={styles.correction}>
            <label htmlFor={`correction-${statement.id}`}>{t.summary.correctionLabel}</label>
            <TextArea
              id={`correction-${statement.id}`}
              value={correction}
              maxLength={MAX_SUMMARY_TEXT}
              onChange={(event) => setCorrection(event.target.value)}
              placeholder={t.summary.correctionPlaceholder}
              autoFocus
            />
            <div className={styles.formActions}>
              <Button
                variant="primary"
                size="sm"
                disabled={busy || !canReact}
                onClick={() =>
                  void act(statement.id, () =>
                    latest.current.reactToStatement(room.id, statement.id, open.version, 'notRight', correction.trim() || undefined),
                  )
                }
              >
                {t.summary.sendCorrection}
              </Button>
              <Button variant="quiet" size="sm" onClick={close}>
                {t.summary.cancel}
              </Button>
            </div>
          </div>
        )}
        {isConsultant && (
          <>
            {statement.group === 'early' && (
              <Button
                variant="primary"
                size="sm"
                icon="check"
                disabled={busy}
                onClick={() => void act(statement.id, () => latest.current.confirmStatement(room.id, statement.id))}
              >
                {c.summary.confirm}
              </Button>
            )}
            <Button
              size="sm"
              icon="edit"
              iconOnly
              disabled={busy}
              onClick={() => {
                close()
                setForm(formOf(statement))
                setOpen({ kind: 'edit', id: statement.id })
              }}
            >
              {c.summary.edit}
            </Button>
            <Button
              variant="quiet"
              size="sm"
              icon="remove"
              iconOnly
              disabled={busy}
              onClick={() => {
                setRemoveError(null)
                setRemoving(statement)
              }}
            >
              {c.summary.remove}
            </Button>
          </>
        )}
        {here && (
          <div role="alert" className={styles.problem}>
            <NoticeBox tone="amber">{here}</NoticeBox>
          </div>
        )}
      </StatementCard>
    )
  }

  const renderAdd = (group: 'early' | 'open') =>
    open?.kind === 'add' && open.group === group ? (
      <SummaryForm
        id={`add-${group}`}
        title={group === 'early' ? c.summary.addTitle : c.summary.addQuestionTitle}
        form={form}
        onChange={setForm}
        people={people()}
        canChangeKind={false}
        submitLabel={c.summary.add}
        busy={busy}
        error={problem?.at === `add-${group}` ? problem.text : null}
        onSubmit={() => void act(`add-${group}`, () => latest.current.addStatement(room.id, toInput(form)))}
        onCancel={close}
      />
    ) : (
      <Button
        variant="quiet"
        size="sm"
        icon="add"
        onClick={() => {
          close()
          setForm(newForm(group))
          setOpen({ kind: 'add', group })
        }}
      >
        {group === 'early' ? c.summary.addStatement : c.summary.addQuestion}
      </Button>
    )

  // Demo only: the real export is milestone 3, so the api build has no button.
  const exportSummary = () => {
    const text = exportText(statements ?? [], lang, t, `${t.app.name} — ${room.title[lang]}`)
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }))
    const link = document.createElement('a')
    link.href = url
    link.download = `${room.id}-shared-summary.txt`
    link.click()
    URL.revokeObjectURL(url)
  }

  return (
    <>
      <SummaryView
        ownerId={isConsultant ? undefined : me?.id}
        statements={statements}
        failed={failed}
        onRetry={() => void reload()}
        renderStatement={renderStatement}
        renderAdd={isConsultant ? renderAdd : undefined}
        notice={unsent !== null && (
          <div className={styles.correction} role="alert">
            <NoticeBox tone="amber">{t.errors.summaryClosed}</NoticeBox>
            {unsent && <TextArea readOnly value={unsent} aria-label={t.summary.correctionLabel} />}
            <div className={styles.formActions}>
              <Button variant="quiet" size="sm" onClick={() => setUnsent(null)}>{t.summary.cancel}</Button>
            </div>
          </div>
        )}
        aside={
          __DEMO__ &&
          isConsultant && (
            <Button icon="download" onClick={exportSummary}>
              {c.summary.export}
            </Button>
          )
        }
      />
      {removing && (
        <ConfirmDialog
          title={c.summary.removeTitle}
          body={c.summary.removeBody}
          confirmLabel={c.summary.removeConfirm}
          danger
          busy={busy}
          error={removeError}
          onConfirm={() => {
            if (busy) return
            setBusy(true)
            setRemoveError(null)
            latest.current.removeStatement(room.id, removing.id).then(
              () => {
                setRemoving(null)
                return reload()
              },
              (failure: unknown) => {
                setRemoveError(failure instanceof ApiError ? failure.consultantKey : 'generic')
                return reload()
              },
            ).finally(() => setBusy(false))
          }}
          onClose={() => setRemoving(null)}
        />
      )}
    </>
  )
}
