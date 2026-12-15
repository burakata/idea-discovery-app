// The room's frame, the same in both builds: it loads the room through the store and
// hands it to the screens (the idea page, the shared summary, and the demo's own).
import { useCallback, useEffect, useRef, useState } from 'react'
import { Navigate, Outlet, useLocation, useMatch, useParams } from 'react-router-dom'
import { ApiError } from './api/client'
import { AppShell, Page } from './components/AppShell'
import { Button } from './components/Button'
import { NoticeBox } from './components/Card'
import { PublicPage } from './components/PublicPage'
import type { Room } from './state/context'
import { DEMO_POLL_MS } from './state/conversationFeed'
import { noProposals } from './state/draftFeed'
import { draftFeedEnabled, waitingTotal } from './state/draftRules'
import { keepsRoom } from './state/roomRules'
import { RoomSyncContext, sameConversations } from './state/roomSync'
import { useStore } from './state/store'
import { DraftsContext, useDraftFeed } from './state/useDraftFeed'
import { useT } from './strings'

// `queueCount` is the demo's own count, which also holds its summary and job-flow proposals.
export function RoomLayout({ queueCount }: { queueCount?: number }) {
  const { projectId = '' } = useParams()
  const { pathname } = useLocation()
  const store = useStore()
  const { loadRoom, me } = store
  const { t } = useT()
  const [room, setRoom] = useState<Room | null>(null)
  const [problem, setProblem] = useState<unknown>(null)
  // Counts the presses of "Try again", each of which loads the room once more.
  const [attempt, setAttempt] = useState(0)
  const held = useRef<Room | null>(null)
  held.current = room

  // Burak's drafts, read for his queue and its badge. Owners never ask for them.
  const shown = room?.id === projectId ? room : null
  const editingIdea = !!useMatch('/projects/:projectId/idea-page')
  const editingProject = !!useMatch('/projects/:projectId/edit')
  const managingPeople = !!useMatch('/projects/:projectId/people')
  // Showing navigation on a management page must not dismiss a waiting reminder.
  const visit = editingIdea || editingProject || managingPeople ? 'management' : 'room'
  const drafts = useDraftFeed(
    projectId,
    draftFeedEnabled(me, shown, editingIdea),
    store,
    __DEMO__ ? DEMO_POLL_MS : undefined,
  )

  // The discussion reports a changed conversation list; the room is loaded again from the store.
  // A failure here is left alone: the next load of the room says what is wrong.
  const syncConversations = useCallback(
    (list: Room['conversations']) => {
      if (!held.current || sameConversations(held.current.conversations, list)) return
      // An answer for another project (the person moved on meanwhile) is ignored.
      loadRoom(projectId).then((loaded) => {
        if (loaded.id === projectId) setRoom(loaded)
      }, () => {})
    },
    // The demo's loadRoom changes identity with its state; the project is what matters.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [projectId],
  )

  // Loaded again when the person moves inside the room, or the viewer changes (the demo's
  // View as), so a change made on another screen (a new title, a job-flow step the demo's
  // Burak approved) shows at once. The old room stays on screen meanwhile.
  useEffect(() => {
    let current = true
    loadRoom(projectId, visit).then(
      (loaded) => {
        if (!current) return
        setRoom(loaded)
        setProblem(null)
      },
      (failure: unknown) => {
        if (current) setProblem(failure)
      },
    )
    return () => {
      current = false
    }
    // The demo's loadRoom changes identity on every change of its state; only the place and
    // the viewer matter.
  }, [projectId, pathname, me?.id, attempt, visit])

  // The project is gone, or this person is not in it. The api client has set the notice.
  // A 401 signs the person out, and the signed-in route above sends them home.
  if (problem instanceof ApiError && problem.status === 404) return <Navigate to="/projects" replace />

  const failureNotice = problem ? (
    <>
      <div role="alert">
        <NoticeBox tone="amber">{t.errors[problem instanceof ApiError ? problem.key : 'generic']}</NoticeBox>
      </div>
      <div>
        <Button
          onClick={() => {
            setProblem(null)
            setAttempt(attempt + 1)
          }}
        >
          {t.app.tryAgain}
        </Button>
      </div>
    </>
  ) : null

  // A room already on screen stays when loading it again fails: what was typed in it is kept.
  if (problem && !keepsRoom(room?.id, projectId, problem)) {
    return (
      <AppShell>
        <Page>{failureNotice}</Page>
      </AppShell>
    )
  }

  if (!room || room.id !== projectId) {
    return (
      <PublicPage>
        <p role="status">{t.app.loading}</p>
      </PublicPage>
    )
  }

  return (
    <AppShell room={room} alert={failureNotice} queueCount={queueCount ?? waitingTotal(drafts?.drafts ?? [], drafts?.proposals ?? noProposals, drafts?.outputDrafts.length)}>
      <RoomSyncContext.Provider value={syncConversations}>
        <DraftsContext.Provider value={drafts}>
          <Outlet context={room} />
        </DraftsContext.Provider>
      </RoomSyncContext.Provider>
    </AppShell>
  )
}
