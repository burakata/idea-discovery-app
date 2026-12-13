import { useEffect, useRef, type ReactNode } from 'react'
import { BrowserRouter, Navigate, Outlet, Route, Routes, useLocation, useParams } from 'react-router-dom'
import { AppShell, BookmarkContext } from './components/AppShell'
import { PublicPage } from './components/PublicPage'
import { PrototypeBar } from './components/PrototypeBar'
import { DemoRoomLayout, demoRoutes } from './DemoRoutes'
import { RoomLayout } from './RoomLayout'
import AskToJoin from './screens/AskToJoin'
import CouldNotConnect from './screens/CouldNotConnect'
import Activity from './screens/Activity'
import Discussion from './screens/Discussion'
import Home from './screens/Home'
import Privacy from './screens/Privacy'
import Idea from './screens/Idea'
import IdeaPageForm from './screens/IdeaPageForm'
import People from './screens/People'
import Print from './screens/Print'
import ProjectForm from './screens/ProjectForm'
import Projects from './screens/Projects'
import Queue from './screens/Queue'
import SignIn from './screens/SignIn'
import Summary from './screens/Summary'
import { roomPath } from './state/roomRules'
import { landingRoom, projectDestination } from './state/sessionRules'
import { StoreProvider, useStore } from './state/store'
import { useT } from './strings'

// Rooms are for signed-in people only; after a 401 the person goes home.
function SignedInOnly() {
  const { status, notice } = useStore()
  const { pathname, search } = useLocation()
  const destination = notice === 'signedOutByYou' ? undefined : projectDestination(pathname + search)
  return status === 'signedIn' ? <Outlet /> : <Navigate to="/" replace state={{ destination }} />
}

function StartPage({ list = false }: { list?: boolean }) {
  const { me, projects, notice, projectsError } = useStore()
  const { t } = useT()
  const { state } = useLocation()
  if (!me) return <Home destination={projectDestination(state?.destination)} />
  if (!list && !notice && !projectsError) {
    if (!projects) return <PublicPage><p role="status">{t.app.loading}</p></PublicPage>
    const room = landingRoom(me.isConsultant, projects, state?.destination)
    if (room) return <Navigate to={room} replace />
  }
  return <AppShell><Projects /></AppShell>
}

// Burak's screens: anyone else goes back to the list.
function ConsultantScreen({ children }: { children: ReactNode }) {
  const { me } = useStore()
  return me?.isConsultant ? <AppShell>{children}</AppShell> : <Navigate to="/" replace />
}

// Burak's queue and AI activity: anyone else goes back to the room's idea page.
function QueueScreen({ activity }: { activity?: boolean }) {
  const { me } = useStore()
  const { projectId } = useParams()
  if (!me?.isConsultant) return <Navigate to={projectId ? roomPath(projectId) : '/'} replace />
  return activity ? <Activity /> : <Queue />
}

function AppRoutes() {
  const { status, me } = useStore()
  const { lang, t } = useT()
  const { pathname } = useLocation()
  const bookmark = useRef(false)

  useEffect(() => {
    if (status === 'signedOut' || pathname === '/sign-in' || pathname === '/sign-in/') bookmark.current = true
  }, [status, pathname])

  useEffect(() => {
    document.documentElement.lang = lang
  }, [lang])

  // Until the app knows whether anyone is signed in, it shows the page frame and
  // a short line: not the home, and certainly not a project.
  if (status === 'checking') {
    return (
      <PublicPage>
        <p role="status">{t.app.loading}</p>
      </PublicPage>
    )
  }

  // The pages that need nobody signed in.
  const openRoutes = (
    <>
      <Route path="/sign-in" element={<SignIn />} />
      {/* The privacy notice is open to everyone, signed in or not. */}
      <Route path="/privacy" element={<Privacy />} />
      {/* Outside the signed-in shell: the person asking has no account yet. */}
      <Route path="/join/:code" element={<AskToJoin />} />
    </>
  )

  // We do not know whether anyone is signed in. The address stays, so trying again lands there.
  if (status === 'unreachable') {
    return (
      <Routes>
        {openRoutes}
        <Route path="*" element={<CouldNotConnect />} />
      </Routes>
    )
  }

  return (
    <BookmarkContext.Provider value={bookmark}>
    <Routes key={me?.id ?? 'guest'}>
      {openRoutes}
      <Route path="/" element={<StartPage />} />
      <Route path="/projects" element={status === 'signedIn' ? <StartPage list /> : <Navigate to="/" replace />} />
      <Route path="/projects/new" element={<ConsultantScreen><ProjectForm /></ConsultantScreen>} />
      <Route path="/projects/:projectId/edit" element={<ConsultantScreen><ProjectForm /></ConsultantScreen>} />
      <Route path="/projects/:projectId/idea-page" element={<ConsultantScreen><IdeaPageForm /></ConsultantScreen>} />
      <Route path="/projects/:projectId/people" element={<ConsultantScreen><People /></ConsultantScreen>} />
      {/* A project's room, for both builds. Rooms are for signed-in people only. */}
      <Route element={<SignedInOnly />}>
        <Route path="/projects/:projectId" element={__DEMO__ ? <DemoRoomLayout /> : <RoomLayout />}>
          <Route index element={<Idea />} />
          <Route path="discussion" element={<Discussion />} />
          <Route path="summary" element={<Summary />} />
          <Route path="print" element={<Print />} />
          <Route path="queue" element={<QueueScreen />} />
          <Route path="activity" element={<QueueScreen activity />} />
          {/* The demo's private notes. */}
          {__DEMO__ && demoRoutes}
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
    </BookmarkContext.Provider>
  )
}

export default function App() {
  return (
    <StoreProvider>
      <BrowserRouter basename={import.meta.env.BASE_URL.replace(/\/$/, '')}>
        {__DEMO__ && <PrototypeBar />}
        <AppRoutes />
      </BrowserRouter>
    </StoreProvider>
  )
}
