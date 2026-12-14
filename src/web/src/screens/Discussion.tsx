import { useEffect, useLayoutEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import { Link, Navigate, useNavigate, useOutletContext, useSearchParams } from 'react-router-dom'
import { ApiError, type ErrorKey } from '../api/client'
import { ActionMenu, type ActionItem } from '../components/ActionMenu'
import { ParticipantRow, type AvatarTone } from '../components/Avatar'
import { Button } from '../components/Button'
import { Empty, NoticeBox } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Select, TextArea } from '../components/Field'
import { Icon } from '../components/Icon'
import { useIsDesktop } from '../components/useIsDesktop'
import { MessageBubble } from '../components/MessageBubble'
import { ModeSwitch } from '../components/ModeSwitch'
import { Pill } from '../components/Pill'
import { Question } from '../components/Question'
import { isOff, needsOffConfirm, showsPausedLine, switchMode } from '../state/aiMode'
import type { AiMode, ConversationStage, ConversationSummary, Room } from '../state/context'
import { hasOpenDraft, showsAsk } from '../state/draftRules'
import { leadCommands, reviewerFocuses } from '../state/facilitator'
import {
  conversationControls,
  hasDiscussion,
  keptOnFinish,
  MAX_MESSAGE_LENGTH,
  outgoingMessage,
  participantCount,
  participantRows,
  roomPath,
  shownConversation,
  showsAfterSend,
} from '../state/roomRules'
import { optionLabel, selectedOption } from '../state/questionRules'
import { markReadersNoteSeen, readersNoteSeen } from '../state/readersNote'
import { isNearBottom, scrollAfterResize, threadMove } from '../state/threadScroll'
import { useRoomSync } from '../state/roomSync'
import { useStore } from '../state/store'
import { answerLeftBehind, forgetDraft, leftBehind, readDraft, saveDraft, stillSentDraft, type UnsentDraft } from '../state/unsentText'
import { DEMO_POLL_MS } from '../state/conversationFeed'
import { useConversationFeed } from '../state/useConversationFeed'
import { useDrafts } from '../state/useDraftFeed'
import { fill, useT } from '../strings'
import { consultant as c } from '../strings/consultant'
import { useDemoT } from '../strings/demo'
import { draftError } from './draftErrors'
import styles from './Discussion.module.css'

// The text box stops at the API's limit and a count shows near it.
const COUNT_FROM = 3500
// How long the answer to "Ask the AI assistant" stays on screen.
const ASK_NOTE_MS = 8000

// Enter sends on a desktop (a fine pointer or a wide window, the breakpoint the shell uses);
// on a phone Enter is a new line and the Send button sends.
const sendsOnEnter = () => window.matchMedia('(pointer: fine), (min-width: 900px)').matches

// The discussion, the same screen in both builds.
export default function Discussion() {
  const room = useOutletContext<Room>()
  const { me } = useStore()
  // Neither switching projects nor the demo's View as may leave a draft in the wrong box.
  return hasDiscussion(room) ? <Thread key={`${room.id}/${me?.id}`} room={room} /> : <Navigate to={roomPath(room.id)} replace />
}

function actionKey(failure: unknown): ErrorKey {
  return failure instanceof ApiError ? failure.key : 'generic'
}

function Thread({ room }: { room: Room }) {
  const store = useStore()
  const { me } = store
  const { t, lang, time, translationOf, pick } = useT()
  // The demo's own text (scripted tag, simulated notice) only exists in the demo build.
  const demo = __DEMO__ ? useDemoT() : null
  const [params, setParams] = useSearchParams()
  const { feed, state, conversations, number } = useConversationFeed(
    room.id,
    room.conversations,
    params.get('c'),
    store,
    __DEMO__ ? DEMO_POLL_MS : undefined,
    store.languageSaves,
    lang,
  )

  const [draft, setDraft] = useState<UnsentDraft & { number: number | null }>({ number: null, text: '', choice: null })
  const [sending, setSending] = useState(false)
  // Both belong to one conversation, so neither shows above another.
  const [sendError, setSendError] = useState<{ number: number; key: ErrorKey } | null>(null)
  const [refused, setRefused] = useState<number | null>(null)
  const userId = me?.id ?? ''
  const placeOf = (conversation: number) => ({ userId, projectId: room.id, number: conversation })
  const [gone, setGone] = useState(false)
  const [announcement, setAnnouncement] = useState('')
  const seen = useRef<Set<string> | null>(null)
  const sync = useRoomSync()
  const [showPeople, setShowPeople] = useState(false)
  const [finishing, setFinishing] = useState(false)
  // Burak's AI mode on a phone: the dialog with the three options, and the confirmation for Off.
  const [choosingMode, setChoosingMode] = useState(false)
  const [confirmingOff, setConfirmingOff] = useState(false)
  const wide = useIsDesktop()
  const navigate = useNavigate()
  const [busy, setBusy] = useState(false)
  const [actionError, setActionError] = useState<ErrorKey | null>(null)
  // Burak asked the Lead for a draft in this conversation: what he is told, or the refusal.
  const drafts = useDrafts()
  // `queued` is a refusal because a draft already waits, so the line links to it.
  const [ask, setAsk] = useState<{ number: number; line: string | null; queued: boolean; text: string } | null>(null)
  // Address only the next shared message to the assistant. Never restore this from storage.
  const [askLeadIn, setAskLeadIn] = useState<number | null>(null)
  const [readersNote, setReadersNote] = useState(() => !readersNoteSeen(me?.id ?? ''))
  const threadRef = useRef<HTMLUListElement>(null)
  // Whether the thread follows new messages: the reader is at its bottom, or has just sent.
  const following = useRef(true)
  const scrolled = useRef({ number: 0, count: 0 })
  const [newBelow, setNewBelow] = useState(false)

  const messages = state?.messages ?? []
  const lastMessage = messages[messages.length - 1]
  const isConsultant = me?.isConsultant === true
  const controls = conversationControls({ isConsultant }, { ...room, conversations }, number)
  const shown = conversations.find((conversation) => conversation.number === number)
  const nextNumber = Math.max(...conversations.map((conversation) => conversation.number)) + 1
  const mode = switchMode({ isConsultant }, shown)
  const off = isOff(shown)
  const stage = shown?.stage ?? 'understanding'
  const noneActive = !conversations.some((conversation) => conversation.state === 'active')

  // Only plain text can carry over from a finished conversation. An answer and its note
  // always stay with the question, including when the writer returns to a finished thread.
  const shownActive = shown?.state === 'active'
  useLayoutEffect(() => {
    if (draft.number === number) return
    const saved = readDraft(placeOf(number))
    if (saved.text || saved.choice) {
      setDraft({ ...saved, number })
    } else if (draft.choice || !draft.text.trim()) {
      const carried = leftBehind(placeOf(number), conversations)
      setDraft({ text: carried?.text ?? '', number: carried?.number ?? null, choice: null })
    }
  }, [userId, room.id, number, shownActive])

  // Editing or sending carried text can leave an earlier answer as the newest draft.
  const [answerNumber, setAnswerNumber] = useState<number | null>(null)
  useLayoutEffect(() => {
    setAnswerNumber(answerLeftBehind(placeOf(number), conversations))
  }, [userId, room.id, number, conversations, draft.number])

  const keepDraft = (next: UnsentDraft) => {
    // Editing carried text moves it here, unless another tab has already changed the original.
    if (draft.number !== null && draft.number !== number) forgetDraft(placeOf(draft.number), draft)
    saveDraft(placeOf(number), next)
    setDraft({ ...next, number })
  }

  const waitingForReply = showsAfterSend(me, controls.canWrite, lastMessage)

  // The thread element scrolls, never the window.
  const toBottom = () => {
    following.current = true
    setNewBelow(false)
    const thread = threadRef.current
    if (thread) thread.scrollTop = thread.scrollHeight
  }

  useLayoutEffect(() => {
    const before = scrolled.current
    const switched = before.number !== number
    if (switched) following.current = true
    scrolled.current = { number, count: messages.length }
    const move = threadMove(following.current, !switched && messages.length > before.count)
    if (move === 'bottom') toBottom()
    else if (move === 'offer') setNewBelow(true)
  }, [number, state?.messages, waitingForReply])

  useEffect(() => {
    const thread = threadRef.current
    if (!thread) return
    const observer = new ResizeObserver(() => {
      if (!following.current) return
      const chosen = thread.querySelector('[aria-pressed="true"]')
      const top = chosen ? chosen.getBoundingClientRect().top - thread.getBoundingClientRect().top : null
      thread.scrollTop = scrollAfterResize(thread, top)
    })
    observer.observe(thread)
    return () => observer.disconnect()
  }, [])

  const onScroll = () => {
    if (!threadRef.current) return
    following.current = isNearBottom(threadRef.current)
    if (following.current) setNewBelow(false)
  }

  // The sidebar and the participants follow the list this screen keeps up to date.
  const polled = state?.conversations
  useEffect(() => {
    if (polled) sync(polled)
  }, [polled, sync])

  // Announces only what arrives after the first read of a conversation, and not own messages.
  const loaded = state?.loaded === true
  useEffect(() => {
    if (!loaded) {
      seen.current = null
      return
    }
    if (!seen.current) {
      seen.current = new Set(messages.map((message) => message.id))
      return
    }
    const known = seen.current
    const fresh = messages.filter((message) => !known.has(message.id))
    fresh.forEach((message) => known.add(message.id))
    const other = fresh.filter((message) => message.authorId !== me?.id).at(-1)
    if (other) setAnnouncement(fill(t.discussion.newMessage, { name: other.authorRole === 'assistant' ? t.roles.assistant : other.authorName || t.discussion.formerParticipant }))
  }, [loaded, messages, me?.id, t])

  // The answer to asking is a short-lived note over the thread, not a row that stays.
  useEffect(() => {
    if (!ask) return
    const timer = setTimeout(() => setAsk(null), ASK_NOTE_MS)
    return () => clearTimeout(timer)
  }, [ask])

  const numberText = (value: number) => fill(t.room.conversation, { number: String(value) })

  const entryLabel = (conversation: ConversationSummary) =>
    `${numberText(conversation.number)} · ${
      conversation.state === 'active'
        ? t.room.active
        : conversation.finishedAt
          ? fill(t.room.finishedOn, { date: time(conversation.finishedAt) })
          : t.room.finished
    }`

  // The address names a conversation only when it is not the one shown by default.
  const choose = (value: number) => {
    const next = new URLSearchParams(params)
    if (value === shownConversation(conversations)?.number) next.delete('c')
    else next.set('c', String(value))
    setParams(next, { replace: true })
  }

  const canAnswer = controls.canWrite && refused !== number && !isConsultant
  const choice = draft.number === number ? draft.choice : null
  const chosen = choice && loaded ? selectedOption(messages, choice) : undefined
  const chosenLabel = chosen
    ? optionLabel(chosen, lang, { somethingElse: t.discussion.somethingElse, notDecided: t.discussion.notDecided })
    : null
  const picked = canAnswer ? chosen : undefined
  // Never treat a note as a standalone message while loading, or if the question has gone.
  const unresolved = draft.choice !== null && !picked
  const canAsk = canAnswer && !off && !choice
  const asking = canAsk && askLeadIn === number
  const { text: outgoing, tooLong } = outgoingMessage(draft.text, chosenLabel, asking)
  const canSend = controls.canWrite && !unresolved && !!outgoing && !sending && !tooLong
  const placeholder = choice
    ? t.discussion.answerNoteLabel
    : asking ? t.discussion.questionPlaceholder : t.discussion.placeholder

  useEffect(() => {
    if (!asking) setAskLeadIn(null)
  }, [asking])

  const chooseOption = (messageId: string, optionId: string) => {
    setSendError(null)
    setAskLeadIn(null)
    const clear = choice?.messageId === messageId && choice.optionId === optionId
    keepDraft({ text: draft.text, choice: clear ? null : { messageId, optionId } })
  }

  const submit = async (event?: FormEvent) => {
    event?.preventDefault()
    if (!canSend || !feed) return
    setSending(true)
    setSendError(null)
    try {
      const posted = await store.postMessage(room.id, number, outgoing, picked?.id)
      // Whoever sends sees their own message, wherever they were reading.
      toBottom()
      // Shown only if this conversation is still the one shown; the feed checks.
      feed.add(number, posted)
      forgetDraft(placeOf(number), draft)
      if (draft.number !== null && draft.number !== number) forgetDraft(placeOf(draft.number), draft)
      // A different answer or new text may already be in the box.
      setDraft((current) =>
        stillSentDraft(current.number, current, number, draft.number, draft)
          ? { number: null, text: '', choice: null }
          : current,
      )
      setAskLeadIn(null)
      // Look again at once, so a message never sits under a conversation just finished.
      feed.refresh()
    } catch (failure) {
      // The typed text stays. A 404 sends the person to their list. A 409 says the
      // conversation was finished meanwhile: the text stays, read-only, with a notice.
      if (failure instanceof ApiError && failure.status === 404) setGone(true)
      else if (failure instanceof ApiError && failure.status === 409) {
        setRefused(number)
        feed.refresh()
      } else setSendError({ number, key: actionKey(failure) })
    } finally {
      setSending(false)
    }
  }

  const sendOnEnter = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && !event.shiftKey && sendsOnEnter()) {
      event.preventDefault()
      void submit()
    }
  }

  const run = async (work: () => Promise<unknown>, done: () => void) => {
    if (busy) return
    setBusy(true)
    setActionError(null)
    try {
      await work()
      done()
      feed?.refresh()
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 404) setGone(true)
      setActionError(actionKey(failure))
      // The state may differ from what is shown: look again.
      if (failure instanceof ApiError && failure.status === 409) feed?.refresh()
    } finally {
      setBusy(false)
    }
  }

  // Asking is Burak's alone; the draft or answer then waits in his queue, not here.
  const askWith = async (work: () => Promise<void>, line: string = c.discussion.asked) => {
    if (busy) return
    setBusy(true)
    try {
      await work()
      setAsk({ number, line: null, queued: false, text: line })
    } catch (failure) {
      setAsk({
        number,
        line: draftError(failure),
        queued: failure instanceof ApiError && failure.consultantKey === 'draftOpen',
        text: line,
      })
    } finally {
      setBusy(false)
      // After a refusal the queue may differ from what Burak thinks: read it again.
      drafts?.refresh()
    }
  }

  // Turning the assistant off closes the draft that waits, so Burak is asked first only then.
  const changeMode = (next: AiMode) => {
    if (mode === null || next === mode) return
    if (needsOffConfirm(next, mode, hasOpenDraft(drafts?.drafts ?? []))) {
      setActionError(null)
      setConfirmingOff(true)
      return
    }
    void setMode(next)
  }

  const setMode = (next: AiMode) =>
    run(
      () => store.setAiMode(room.id, number, next),
      () => {
        setConfirmingOff(false)
        setChoosingMode(false)
        // The queue changes with the mode: read it again.
        drafts?.refresh()
      },
    )

  const changeStage = (next: ConversationStage) =>
    run(
      () => store.setStage(room.id, number, next),
      () => {},
    )

  const finish = () =>
    run(
      () => store.finishConversation(room.id),
      () => setFinishing(false),
    )

  // The new conversation becomes the one shown, unless the address names another.
  const start = () =>
    run(
      () => store.startConversation(room.id),
      () => setParams(new URLSearchParams(), { replace: true }),
    )

  // Unsent text that cannot go where it was written: shown read-only, or carried to another
  // conversation, always with the notice.
  const hasDraft = draft.text.trim() !== '' || !!choice
  // Only where the text was typed: in another conversation it waits for the writer's return.
  const stranded = hasDraft && draft.number === number && (!controls.canWrite || refused === number)
  const carried = hasDraft && !stranded && draft.number !== null && draft.number !== number
  const newer = shownConversation(conversations)
  const newerNumber = newer && newer.state === 'active' && newer.number !== number ? newer.number : null
  const showSend = sendError?.number === number ? sendError.key : null

  const discardAnswer = () => {
    forgetDraft(placeOf(number), draft)
    setDraft({ number: null, text: '', choice: null })
  }

  // A 409 closes the box immediately, even if the writer discards the draft before the next poll.
  const composerShown = controls.canWrite && refused !== number
  useEffect(() => {
    if (readersNote && composerShown) markReadersNoteSeen(userId)
  }, [readersNote, composerShown, userId])

  if (gone || state?.gone) return <Navigate to="/" replace />

  const askShown = isConsultant && ask?.number === number ? ask : null
  const paused = showsPausedLine(me, shown, controls.canWrite)
  const modeSwitch = (hideLabel: boolean) => (
    <ModeSwitch
      hideLabel={hideLabel}
      label={t.discussion.aiMode}
      value={mode ?? 'review'}
      onChange={changeMode}
      names={t.discussion.modes}
      help={t.discussion.modeHelp}
      disabled={busy}
    />
  )

  // Burak's "Ask the AI assistant" menu: the Playbook's controls (PRD R17). The Lead's need the assistant on;
  // the reviewer and the summary work in every mode. Nothing here reaches owners: it all waits for him.
  const f = c.facilitator
  const stay = shown?.stayHighLevel === true
  const askItems: ActionItem[] = [
    {
      label: f.reply.label,
      hint: off ? t.discussion.askOff : f.reply.hint,
      disabled: busy || off,
      onSelect: () => void askWith(() => store.askLead(room.id, number)),
    },
    ...leadCommands.map((key) => ({
      label: f.commands[key].label,
      hint: off ? t.discussion.askOff : f.commands[key].hint,
      disabled: busy || off,
      onSelect: () => void askWith(() => store.askLead(room.id, number, key)),
    })),
    ...reviewerFocuses.map((key) => ({
      label: f.focuses[key].label,
      hint: f.focuses[key].hint,
      disabled: busy,
      onSelect: () =>
        void askWith(() => store.askSpecialist(room.id, 'clarity_reviewer', undefined, key), c.discussion.askedElsewhere),
    })),
    {
      label: f.summarise.label,
      hint: f.summarise.hint,
      disabled: busy,
      onSelect: () => void askWith(() => store.askForProposals(room.id), c.discussion.askedElsewhere),
    },
    {
      label: f.callSpecialist.label,
      hint: f.callSpecialist.hint,
      onSelect: () => navigate(roomPath(room.id, 'queue'), { state: { callSpecialist: true } }),
    },
    {
      label: stay ? f.stayHighLevel.on.label : f.stayHighLevel.off.label,
      hint: stay ? f.stayHighLevel.on.hint : f.stayHighLevel.off.hint,
      disabled: busy,
      onSelect: () => void run(() => store.setStayHighLevel(room.id, number, !stay), () => undefined),
    },
  ]

  const participants = (
    <>
      <ul>
        {participantRows(room).map((row) => (
          <ParticipantRow
            key={row.userId}
            name={row.name}
            role={t.roles[row.role]}
            tone={row.userId === me?.id ? 'mine' : row.role}
          />
        ))}
        {/* The assistant is no member, so it is not in participantRows (the people who can sign in). */}
        <ParticipantRow name={t.roles.assistant} role={off ? t.discussion.assistantPaused : t.discussion.assistantRole} tone="assistant" />
      </ul>
      {demo && <NoticeBox title={demo.discussion.simulatedTitle}>{demo.discussion.simulatedBody}</NoticeBox>}
    </>
  )

  return (
    <div className={styles.layout}>
      <section className={styles.panel}>
        <header className={styles.head}>
          <div>
            {/* On phones the topic is the heading; the picker below carries the number and status. */}
            <h1>
              {!wide && shown?.topic ? pick(shown.topic).text : numberText(number)}
              {wide && shown && (
                <Pill tone={shown.state === 'active' ? 'green' : 'neutral'}>
                  {shown.state === 'active' ? t.room.active : t.room.finished}
                </Pill>
              )}
              {isConsultant && shown?.state === 'active' && shown.stayHighLevel === true && (
                <Pill tone="info">{c.facilitator.stayHighLevel.pill}</Pill>
              )}
            </h1>
            {shown && isConsultant && shown.state === 'active' ? (
              <label className={styles.stage}>
                <span>{t.discussion.stageLabel}</span>
                <Select
                  value={stage}
                  disabled={busy}
                  onChange={(event) => void changeStage(event.target.value as ConversationStage)}
                >
                  {(Object.keys(t.discussion.stages) as ConversationStage[]).map((value) => (
                    <option key={value} value={value}>
                      {t.discussion.stages[value]}
                    </option>
                  ))}
                </Select>
              </label>
            ) : (
              shown && <p className={styles.stageName}>{t.discussion.stages[stage]}</p>
            )}
            {shown?.state === 'active' && <p>{t.discussion.sub}</p>}
          </div>
          <button
            type="button"
            className={styles.peopleButton}
            aria-label={t.discussion.participants}
            onClick={() => setShowPeople(true)}
          >
            <Icon name="people" />
            <span>{t.discussion.participants}</span>
            <span className={styles.peopleCount}>{participantCount(room)}</span>
          </button>
        </header>

        {(conversations.length > 1 || controls.canFinish || controls.canStart) && (
          <div className={styles.bar}>
            {conversations.length > 1 && (
              <div className={styles.picker}>
                <label htmlFor="conversation-picker">{t.discussion.pickLabel}</label>
                <Select
                  id="conversation-picker"
                  value={number}
                  onChange={(event) => choose(Number(event.target.value))}
                >
                  {[...conversations]
                    .sort((a, b) => b.number - a.number)
                    .map((conversation) => (
                      <option key={conversation.number} value={conversation.number}>
                        {entryLabel(conversation)}
                      </option>
                    ))}
                </Select>
              </div>
            )}
            {controls.canFinish && (
              <div className={styles.actions}>
              {showsAsk(me, controls) && <ActionMenu label={c.facilitator.menu} items={askItems} />}
              <ActionMenu
                label={t.discussion.more}
                items={[
                  // On a wide screen the switch sits in the participants panel.
                  ...(mode !== null && !wide
                    ? [
                        {
                          label: fill(t.discussion.aiModeMenu, { mode: t.discussion.modes[mode] }),
                          onSelect: () => {
                            setActionError(null)
                            setChoosingMode(true)
                          },
                        },
                      ]
                    : []),
                  {
                    label: t.discussion.finish,
                    onSelect: () => {
                      setActionError(null)
                      setFinishing(true)
                    },
                  },
                ]}
              />
              </div>
            )}
            {controls.canStart && (
              <Button variant="primary" size="sm" icon="add" disabled={busy} onClick={() => void start()}>
                {fill(t.discussion.start, { number: String(nextNumber) })}
              </Button>
            )}
            {askShown && (
              <div className={styles.toast} role="status">
                {askShown.line ? (
                  <p>
                    {askShown.line}
                    {askShown.queued && (
                      <>
                        {' '}
                        <Link to={roomPath(room.id, 'queue')}>{c.nav.queue}</Link>
                      </>
                    )}
                  </p>
                ) : (
                  <p>
                    {askShown.text.split('{queue}')[0]}
                    <Link to={roomPath(room.id, 'queue')}>{c.nav.queue}</Link>
                    {askShown.text.split('{queue}')[1]}
                  </p>
                )}
              </div>
            )}
          </div>
        )}

        {newerNumber !== null && (
          <p className={styles.newer}>
            {t.discussion.newerTitle}{' '}
            <Link to={roomPath(room.id, 'discussion')} replace>
              {fill(t.discussion.newerGo, { number: String(newerNumber) })}
            </Link>
          </p>
        )}

        {/* Phones only: on desktop the fuller notice sits in the participants panel. */}
        {demo && (
          <p className={styles.simulated}>
            <Icon name="info" size={16} />
            {demo.discussion.simulatedTitle}
          </p>
        )}

        {state?.retrying && (
          <p className={styles.retrying} role="status">
            {t.discussion.retrying}
          </p>
        )}
        {actionError && !finishing && (
          <div className={styles.alert} role="alert">
            <NoticeBox tone="amber">{t.errors[actionError]}</NoticeBox>
          </div>
        )}

        <p className={styles.visuallyHidden} role="status" aria-live="polite">
          {announcement}
        </p>

        <div className={styles.threadWrap}>
        <ul className={styles.thread} ref={threadRef} onScroll={onScroll}>
          {wide && shown?.topic && (
            <li className={styles.topic}>{fill(t.discussion.nextTopic, { topic: pick(shown.topic).text })}</li>
          )}
          {!state?.loaded && (
            <li>
              <Empty>{t.discussion.loading}</Empty>
            </li>
          )}
          {state?.loaded && messages.length === 0 && (
            <li>
              <Empty>{shown?.state === 'finished' ? t.discussion.emptyFinished : t.discussion.empty}</Empty>
            </li>
          )}
          {messages.map((message) => {
            const assistant = message.authorRole === 'assistant'
            const tone: AvatarTone = message.authorRole ?? 'owner'
            return (
              <MessageBubble
                key={message.id}
                name={assistant ? t.roles.assistant : message.authorName || t.discussion.formerParticipant}
                // A writer who has left has no role; the assistant's name already says what it is.
                role={
                  message.authorLeft
                    ? t.discussion.left
                    : message.authorRole && !assistant
                      ? t.roles[message.authorRole]
                      : undefined
                }
                time={time(message.createdAt)}
                text={message.text}
                textLang={message.language}
                tone={tone}
                mine={message.authorId === me?.id}
                tag={message.tag === 'scripted' ? demo?.discussion.scripted : undefined}
                translation={translationOf({ lang: message.language, text: message.text, translation: message.translation ?? undefined })}
                note={message.answersOption ? t.discussion.answerToEarlier : undefined}
              >
                {message.question && (
                  <Question
                    question={message.question}
                    // Owners answer, in the active conversation only; others read who answered what.
                    chosen={picked && choice?.messageId === message.id ? picked.id : undefined}
                    onChoose={canAnswer ? (optionId) => chooseOption(message.id, optionId) : undefined}
                  />
                )}
              </MessageBubble>
            )
          })}
          {waitingForReply && (
            <li className={styles.replyNote}>{paused ? t.discussion.sentPlain : t.discussion.replyMayFollow}</li>
          )}
        </ul>
          {newBelow && (
            <Button size="sm" icon="arrowDown" className={styles.jump} onClick={toBottom}>
              {t.discussion.jumpToNew}
            </Button>
          )}
        </div>

        {composerShown ? (
          <form
            className={styles.composer}
            data-composer
            onSubmit={submit}
            // A press on a button here leaves the focus in the box: otherwise what a short screen
            // hides while typing comes back and moves the button before the click lands.
            onMouseDown={(event) => {
              if ((event.target as Element).closest('button')) event.preventDefault()
            }}
          >
            {paused && <p className={styles.pausedNote}>{t.discussion.aiPaused}</p>}
            {answerNumber !== null && (
              <div className={styles.sendError}>
                <NoticeBox tone="amber">
                  {fill(t.discussion.answerLeftBehind, { number: String(answerNumber) })}{' '}
                  <Link to={`${roomPath(room.id, 'discussion')}?c=${answerNumber}`} replace>
                    {t.discussion.viewAnswer}
                  </Link>
                </NoticeBox>
              </div>
            )}
            {carried && (
              <div className={styles.sendError}>
                <NoticeBox tone="amber">{isConsultant ? t.discussion.draftKeptConsultant : t.discussion.draftKept}</NoticeBox>
              </div>
            )}
            {showSend && (
              <div className={styles.sendError} role="alert">
                <NoticeBox tone="amber">{t.errors[showSend]}</NoticeBox>
              </div>
            )}
            {readersNote && !asking && (
              <div className={styles.readers}>
                <p>{t.discussion.readersNote}</p>
                <Button variant="quiet" size="sm" iconOnly icon="close" onClick={() => setReadersNote(false)}>
                  {t.discussion.close}
                </Button>
              </div>
            )}
            {choice && loaded && (
              <div className={styles.chipRow}>
                <div className={styles.chip}>
                  {unresolved ? <span role="alert">{t.discussion.answerMissing}</span> : <span>{chosenLabel}</span>}
                  <Button
                    variant="quiet"
                    size="sm"
                    iconOnly
                    icon="close"
                    onClick={() => keepDraft({ text: draft.text, choice: null })}
                  >
                    {t.discussion.clearAnswer}
                  </Button>
                </div>
              </div>
            )}
            {canAsk && (
              <div className={styles.chipRow}>
                <Button
                  size="sm"
                  icon={asking ? 'check' : 'assistant'}
                  className={styles.askToggle}
                  aria-pressed={asking}
                  disabled={sending}
                  onClick={(event) => {
                    setAskLeadIn(asking ? null : number)
                    event.currentTarget.form?.querySelector('textarea')?.focus()
                  }}
                >
                  {t.discussion.mention}
                </Button>
                {asking && <span id="question-audience" role="status">{t.discussion.questionAudience}</span>}
              </div>
            )}
            <TextArea
              // On phones the longer button leaves the note's hint too little room for one line.
              rows={choice && !wide ? 2 : 1}
              value={draft.text}
              onChange={(event) => keepDraft({ text: event.target.value, choice })}
              onKeyDown={sendOnEnter}
              placeholder={placeholder}
              aria-label={choice || asking ? placeholder : t.discussion.messageLabel}
              aria-describedby={asking ? 'question-audience' : undefined}
            />
            <Button variant="primary" type="submit" icon="send" disabled={!canSend}>
              {choice ? t.discussion.sendAnswer : asking ? t.discussion.sendQuestion : t.discussion.send}
            </Button>
            {tooLong && (
              <div className={styles.sendError} role="alert">
                <NoticeBox tone="amber">{t.errors.messageTooLong}</NoticeBox>
              </div>
            )}
            {outgoing.length >= COUNT_FROM && (
              <p className={styles.count}>{fill(t.discussion.charCount, { count: String(outgoing.length), max: String(MAX_MESSAGE_LENGTH) })}</p>
            )}
          </form>
        ) : (
          <div className={styles.finished}>
            {stranded && (!choice || loaded) ? (
              <>
                <NoticeBox tone="amber">
                  {choice && !chosen
                    ? t.discussion.finishedAnswerMissing
                    : isConsultant ? t.discussion.draftKeptConsultant : t.discussion.draftKept}
                </NoticeBox>
                {(chosen || draft.text.trim()) && (
                  <TextArea readOnly value={keptOnFinish(draft.text, chosenLabel)} aria-label={t.discussion.messageLabel} />
                )}
                {choice && (
                  <Button variant="quiet" size="sm" onClick={discardAnswer}>
                    {t.discussion.discardDraft}
                  </Button>
                )}
              </>
            ) : (
              <NoticeBox>
                {noneActive
                  ? isConsultant
                    ? t.discussion.finishedNoneConsultant
                    : t.discussion.finishedWaiting
                  : t.discussion.finishedNote}
              </NoticeBox>
            )}
          </div>
        )}
      </section>

      <aside className={styles.side}>
        <h2>{t.discussion.participants}</h2>
        {participants}
        {mode !== null && wide && modeSwitch(false)}
      </aside>

      {showPeople && (
        <div className={styles.scrim} onClick={() => setShowPeople(false)}>
          <div
            className={styles.sheet}
            role="dialog"
            aria-label={t.discussion.participants}
            onClick={(event) => event.stopPropagation()}
          >
            <div className={styles.sheetHead}>
              <h2>{t.discussion.participants}</h2>
              <Button variant="quiet" size="sm" icon="close" onClick={() => setShowPeople(false)}>
                {t.discussion.close}
              </Button>
            </div>
            {participants}
          </div>
        </div>
      )}

      {choosingMode && mode !== null && (
        <Dialog title={t.discussion.aiMode} onClose={() => setChoosingMode(false)} closeLabel={t.discussion.close}>
          <div className={styles.dialogBody}>
            {modeSwitch(true)}
            {actionError && !confirmingOff && (
              <div role="alert">
                <NoticeBox tone="amber">{t.errors[actionError]}</NoticeBox>
              </div>
            )}
          </div>
        </Dialog>
      )}

      {confirmingOff && (
        <Dialog title={t.discussion.modeOffTitle} onClose={() => setConfirmingOff(false)} closeLabel={t.discussion.close}>
          <div className={styles.dialogBody}>
            <p>{t.discussion.modeOffBody}</p>
            {actionError && (
              <div role="alert">
                <NoticeBox tone="amber">{t.errors[actionError]}</NoticeBox>
              </div>
            )}
            <div className={styles.dialogActions}>
              <Button onClick={() => setConfirmingOff(false)} data-autofocus>
                {t.discussion.cancel}
              </Button>
              <Button variant="primary" disabled={busy} onClick={() => void setMode('off')}>
                {t.discussion.modeOffConfirm}
              </Button>
            </div>
          </div>
        </Dialog>
      )}

      {finishing && (
        <Dialog
          title={fill(t.discussion.finishTitle, { number: String(number) })}
          onClose={() => setFinishing(false)}
          closeLabel={t.discussion.close}
        >
          <div className={styles.dialogBody}>
            <p>{t.discussion.finishBody}</p>
            <Button variant="quiet" icon="edit" to={roomPath(room.id, 'idea-page')}>
              {t.discussion.writeNext}
            </Button>
            {actionError && (
              <div role="alert">
                <NoticeBox tone="amber">{t.errors[actionError]}</NoticeBox>
              </div>
            )}
            <div className={styles.dialogActions}>
              <Button onClick={() => setFinishing(false)} data-autofocus>
                {t.discussion.cancel}
              </Button>
              <Button variant="primary" disabled={busy} onClick={() => void finish()}>
                {t.discussion.finishConfirm}
              </Button>
            </div>
          </div>
        </Dialog>
      )}
    </div>
  )
}
