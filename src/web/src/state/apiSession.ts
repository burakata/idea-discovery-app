// The signed-in session against the API, as plain code so its rules can be tested:
// who is signed in, the person's projects and language, and what happens after a
// 401, a failed sign-out or a failed list. apiStore.tsx only connects it to React.
import { ApiError, createApiClient, didNotGetThrough, type ErrorKey } from '../api/client'
import { bilingualFrom, createConsultantApi } from '../api/consultant'
import { createDraftApi } from '../api/drafts'
import { createIdeaApi } from '../api/idea'
import { createJoinApi } from '../api/join'
import { createOutputApi } from '../api/outputs'
import { createOutputDraftApi } from '../api/outputDrafts'
import { createPrivacyApi } from '../api/privacy'
import { createSummaryApi } from '../api/summary'
import { createAgentRunApi } from '../api/agentRuns'
import { createSummaryProposalApi } from '../api/summaryProposals'
import { createConversationApi, emptyContent, toConversations } from '../api/room'
import { browserLang, DEFAULT_LANG, isLang, type Lang } from '../languages'
import { browserClipboard, copyLink, type Clipboard } from './copyLink'
import { languageToSave, projectDestination } from './sessionRules'
import { openQuestionsOf } from './roomRules'
import { forgetUnsent } from './unsentText'
import type {
  InviteInput,
  JoinInput,
  JoinState,
  Me,
  NoticeKey,
  ProjectCard,
  ProjectDraft,
  IdeaPageContent,
  Room,
  SessionStatus,
  SummaryStatement,
} from './context'

const LANGUAGE_KEY = 'idea-discovery-rooms-language'

export interface SessionState {
  status: SessionStatus
  me: Me | null
  guestLanguage: Lang
  // How many language changes the server has saved since the page opened.
  languageSaves: number
  projects: ProjectCard[] | null
  projectsError: ErrorKey | null
  notice: NoticeKey | null
  actionError: ErrorKey | null
}

interface MeResponse {
  id: string
  displayName: string
  uiLanguage: string
  isConsultant: boolean
  emailNotifications?: boolean
}

type ProjectResponse = Record<string, unknown> & { id: string }

// Data from the API is checked where it comes in (docs/engineering.md section 7).
function toMe(body: MeResponse): Me {
  return {
    id: body.id,
    displayName: body.displayName,
    uiLanguage: isLang(body.uiLanguage) ? body.uiLanguage : DEFAULT_LANG,
    isConsultant: body.isConsultant === true,
    // On unless the server says it was turned off.
    emailNotifications: body.emailNotifications !== false,
  }
}

function toCard(project: ProjectResponse): ProjectCard {
  return { id: project.id, title: bilingualFrom(project, 'title') }
}

export interface SessionOptions {
  fetch?: typeof fetch
  announceChange?: () => void
  storage?: Pick<Storage, 'getItem' | 'setItem'> & Partial<Pick<Storage, 'removeItem'>>
  // navigator.languages: used when the visitor has not chosen a language yet.
  browserLanguages?: readonly string[]
  // Where copied links go; the browser's own when not given.
  clipboard?: Clipboard
}

export function createApiSession(options: SessionOptions = {}) {
  const storage = options.storage
  const saved = (() => {
    try {
      const value = storage?.getItem(LANGUAGE_KEY)
      return isLang(value) ? value : null
    } catch {
      return null
    }
  })()

  let state: SessionState = {
    status: 'checking',
    me: null,
    guestLanguage: saved ?? browserLang(options.browserLanguages ?? []),
    languageSaves: 0,
    projects: null,
    projectsError: null,
    notice: null,
    actionError: null,
  }
  const listeners = new Set<() => void>()
  const set = (change: Partial<SessionState>) => {
    state = { ...state, ...change }
    listeners.forEach((listener) => listener())
  }

  const signedOutState = (notice: NoticeKey | null): Partial<SessionState> => ({
    status: 'signedOut',
    me: null,
    projects: null,
    projectsError: null,
    actionError: null,
    notice,
  })

  const api = createApiClient({
    fetch: options.fetch,
    expectedUser: () => state.me?.id ?? 'guest',
    onSessionChanged: () => void start(true),
    // A 401 anywhere returns the person to the home; a 404 sends them to their list.
    onStatus: (effect) => {
      if (effect === 'signedOut') {
        resetIdentity()
        set(signedOutState('signedOut'))
      } else set({ notice: 'projectGone' })
    },
  })

  // "Opened" arms the person's next "something is waiting" email, and tells the server they are here
  // now. Best effort. The server throttles its own write; this only saves most of the requests.
  const openedAt = new Map<string, number>()
  const recordOpened = (projectId: string) => {
    openedAt.set(projectId, Date.now())
    void api.post(`/projects/${encodeURIComponent(projectId)}/opened`).catch(() => {})
  }
  // The room that was opened is still being read, at most once a minute.
  const stillOpen = (projectId: string) => {
    const last = openedAt.get(projectId)
    if (last !== undefined && Date.now() - last >= 60_000) recordOpened(projectId)
  }

  const rememberLanguage = (lang: Lang) => {
    set({ guestLanguage: lang })
    try {
      storage?.setItem(LANGUAGE_KEY, lang)
    } catch {
      // Not remembering the visitor's language is harmless.
    }
  }

  const consultantApi = createConsultantApi(api)
  const joinApi = createJoinApi(api)
  const privacyApi = createPrivacyApi(api)
  const conversationApi = createConversationApi(api)
  const draftApi = createDraftApi(api)
  const summaryApi = createSummaryApi(api)
  const ideaApi = createIdeaApi(api)
  const outputApi = createOutputApi(api)
  const outputDraftApi = createOutputDraftApi(api)
  const proposalApi = createSummaryProposalApi(api)
  const agentRunApi = createAgentRunApi(api)
  const clipboard = () => options.clipboard ?? browserClipboard()

  // Loads can overlap (right after start, or during createProject). Only the newest
  // one may write: an older one that finishes last must not overwrite the list.
  let loadCount = 0
  // Likewise for language saves: only the newest press says whether the choice is saved.
  let languageCount = 0
  let identity = 0

  function resetIdentity() {
    api.forgetCsrfToken()
    identity++
    languageCount++
    loadCount++
    openedAt.clear()
  }

  // The account the page last showed. A recheck clears the screen before it knows the answer,
  // and a 401 then must still say that this person has been signed out.
  let leaving: Me | null = null
  // Focus, pageshow and visibilitychange arrive together: they share one check.
  let checking: Promise<void> | undefined

  // `changed`: the server says another account holds the cookie, so clear the screen first.
  // `quiet`: only reset if the cookie's account differs, so a room that is still ours stays.
  async function start(changed = false, quiet = false) {
    leaving = state.me ?? (state.status === 'signedOut' ? null : leaving)
    if (changed || state.status === 'unreachable') {
      resetIdentity()
      set({ ...signedOutState(null), status: 'checking' })
    }
    const before = identity
    try {
      const me = toMe(await api.get<MeResponse>('/auth/me', { expectSignedOut: true }))
      if (before !== identity || (quiet && me.id === state.me?.id)) return
      resetIdentity()
      set({ ...signedOutState(null), me, status: 'signedIn' })
    } catch (failure) {
      if (before !== identity) return
      if (failure instanceof ApiError && failure.status === 401) {
        if (quiet && !state.me) return
        resetIdentity()
        set(signedOutState(leaving ? 'signedOut' : null))
      } else if (!quiet) set({ status: 'unreachable' })
      return
    }
    await loadProjects()
  }

  async function signedIn(me: Me, chosenLanguage: Lang | null) {
    resetIdentity()
    const toSave = languageToSave(chosenLanguage, me.uiLanguage)
    if (toSave) me.uiLanguage = toSave
    set({ ...signedOutState(null), me, status: 'signedIn' })
    rememberLanguage(me.uiLanguage)
    options.announceChange?.()
    const before = identity
    if (toSave) await api.put('/me/language', { language: toSave }).catch(() => {})
    if (before === identity) void loadProjects()
  }

  async function loadProjects() {
    const mine = ++loadCount
    const newest = () => mine === loadCount
    set({ notice: null, projects: null, projectsError: null })
    try {
      const cards = (await api.get<ProjectResponse[]>('/projects')).map(toCard)
      if (!newest()) return
      set({ projects: cards })
      // The list does not carry introductions. Burak's cards show them, so his list
      // reads each project's details (he has few projects); owners' cards stay title only.
      if (state.me?.isConsultant) {
        const filled = await Promise.all(
          cards.map(async (card) => {
            try {
              return { ...card, lead: (await consultantApi.getProject(card.id, true)).intro }
            } catch {
              return card
            }
          }),
        )
        if (newest() && state.status === 'signedIn') set({ projects: filled })
      }
    } catch (failure) {
      // After a 401 the person is already on the home; any other failure is said out loud.
      if (newest() && state.status === 'signedIn') {
        set({ projectsError: failure instanceof ApiError ? failure.key : 'generic' })
      }
    }
  }

  return {
    getState: () => state,
    subscribe: (listener: () => void) => {
      listeners.add(listener)
      return () => {
        listeners.delete(listener)
      }
    },

    start: () => start(),
    // Another tab's signal carries no data: read whose cookie it is now.
    sessionChanged: () => start(false, true),
    checkSession() {
      if (state.me || state.status === 'signedOut') {
        return (checking ??= start(false, true).finally(() => (checking = undefined)))
      }
    },

    loadProjects,

    setLanguage(lang: Lang) {
      rememberLanguage(lang)
      const me = state.me
      if (!me) return
      // Saved to the account; the screen changes at once.
      set({ me: { ...me, uiLanguage: lang } })
      const mine = ++languageCount
      // Only once the server has it do reads use the new language, so only then is this announced.
      api
        .put('/me/language', { language: lang })
        .then(() => {
          const saved = mine === languageCount && state.actionError === 'languageNotSaved'
          set({ languageSaves: state.languageSaves + 1, ...(saved ? { actionError: null } : {}) })
        })
        // The screen keeps the language chosen; the person is told it was not saved.
        .catch(() => {
          if (mine === languageCount && state.me) set({ actionError: 'languageNotSaved' })
        })
    },

    // Shown at once; if the server does not take it, the switch goes back and the person is told.
    setEmailNotifications(enabled: boolean) {
      const me = state.me
      if (!me) return
      set({ me: { ...me, emailNotifications: enabled } })
      api.put('/me/notifications', { enabled }).catch(() => {
        const current = state.me
        if (current?.id === me.id) set({ me: { ...current, emailNotifications: !enabled }, actionError: 'generic' })
      })
    },

    // The server answers every address alike, and its limit counts by IP address alone. So a
    // request that did not get through says nothing about the address and is passed on.
    async requestLink(email: string, destination?: string) {
      set({ notice: null })
      try {
        await api.post('/auth/request-link', { email, destination: projectDestination(destination) })
      } catch (failure) {
        if (didNotGetThrough(failure)) throw failure
      }
    },

    async redeem(credential: string | { email: string; code: string } | null, chosenLanguage: Lang | null) {
      set({ notice: null })
      if (!credential) throw new ApiError(400, 'link_not_valid')
      const body = typeof credential === 'string' ? { token: credential } : credential
      await signedIn(toMe(await api.post<MeResponse>('/auth/redeem', body)), chosenLanguage)
    },

    // Burak's actions. Each goes through the api client; a change to the project list
    // reloads it. Refusals are thrown as ApiError for the screen to show.
    async createProject(draft: ProjectDraft) {
      const project = await consultantApi.createProject(draft)
      await loadProjects()
      return project.id
    },
    async saveProject(id: string, draft: ProjectDraft) {
      await consultantApi.saveProject(id, draft)
      await loadProjects()
    },
    getProject: consultantApi.getProject,
    uploadProjectImage: consultantApi.uploadImage,
    removeProjectImage: consultantApi.removeImage,
    projectImageUrl: consultantApi.imageUrl,

    // The room: the project and its conversations. A 404 or 401 is handled by the api
    // client (the "project gone" notice, or signing out) before it is thrown here.
    async loadRoom(projectId: string, visit: 'room' | 'management' = 'room'): Promise<Room> {
      const [project, conversations] = await Promise.all([
        consultantApi.getProject(projectId),
        api.get<unknown>(`/projects/${encodeURIComponent(projectId)}/conversations`),
      ])
      if (visit === 'room') recordOpened(projectId)
      return {
        id: project.id,
        title: project.title,
        intro: project.intro,
        imageVersion: project.imageVersion,
        // Emails are Burak's alone; the room never carries them.
        members: project.members.map(({ userId, displayName, role }) => ({ userId, displayName, role })),
        conversations: toConversations(conversations),
        content: emptyContent(),
      }
    },
    // Reuse the room's summary for the open questions and print link when available.
    async loadIdea(projectId: string, summary?: SummaryStatement[]): Promise<IdeaPageContent> {
      const [idea, statements] = await Promise.all([ideaApi.read(projectId), summary ?? summaryApi.list(projectId)])
      const { snapshot, ...rest } = idea
      return {
        ...rest,
        understanding: snapshot ? [snapshot] : [],
        openQuestions: openQuestionsOf(statements),
        hasStatements: statements.length > 0,
      }
    },
    // The discussion: checked and mapped in api/room.ts. A 401 or 404 is handled by the api client.
    listConversations: conversationApi.list,
    // Reading the thread is being in the room, so polling keeps the person "here": no email about
    // what they are watching live.
    async readMessages(projectId: string, number: number, cursor?: string) {
      const page = await conversationApi.read(projectId, number, cursor)
      stillOpen(projectId)
      return page
    },
    postMessage: conversationApi.post,
    finishConversation: conversationApi.finish,
    startConversation: conversationApi.start,
    setAiMode: conversationApi.setAiMode,
    setStage: conversationApi.setStage,
    setStayHighLevel: conversationApi.setStayHighLevel,
    // The assistant's drafts, Burak's alone: the server refuses anyone else, and the screens
    // never ask for an owner.
    listDrafts: draftApi.list,
    askLead: draftApi.ask,
    approveDraft: draftApi.approve,
    rejectDraft: draftApi.reject,
    redraftDraft: draftApi.redraft,
    invite: (projectId: string, input: InviteInput) => consultantApi.invite(projectId, input),
    listInvitations: consultantApi.listInvitations,
    revokeInvitation: consultantApi.revokeInvitation,
    copyInvitationLink: (invitationId: string) =>
      copyLink(() => consultantApi.invitationLink(invitationId), clipboard()),
    copySignInLink: (userId: string) => copyLink(() => consultantApi.signInLink(userId), clipboard()),
    listSessions: consultantApi.listSessions,
    endSession: consultantApi.endSession,
    removeMember: consultantApi.removeMember,
    deletePerson: consultantApi.deletePerson,
    async deleteProject(projectId: string, confirmName: string) {
      const rewritten = await consultantApi.deleteProject(projectId, confirmName)
      await loadProjects()
      return rewritten
    },

    // What Burak types for the idea page and the next conversation: the server refuses anyone else.
    askSummaryEditor: outputDraftApi.ask,
    listOutputDrafts: outputDraftApi.list,
    approveOutputDraft: outputDraftApi.approve,
    rejectOutputDraft: outputDraftApi.reject,
    getOutput: outputApi.get,
    saveOutput: outputApi.save,

    // The shared summary: checked and mapped in api/summary.ts. The server decides who may do what.
    loadSummary: summaryApi.list,
    reactToStatement: summaryApi.react,
    clearReaction: summaryApi.clearReaction,
    addStatement: summaryApi.add,
    confirmStatement: summaryApi.confirm,
    editStatement: summaryApi.edit,
    removeStatement: summaryApi.remove,
    // The Lead's suggestions for the summary, Burak's alone: the server refuses anyone else.
    listProposals: proposalApi.list,
    askForProposals: proposalApi.ask,
    approveProposal: proposalApi.approve,
    rejectProposal: proposalApi.reject,
    // The private specialists, Burak's alone: the server refuses anyone else.
    listAgentRuns: agentRunApi.list,
    askSpecialist: agentRunApi.ask,
    sendRunToQueue: agentRunApi.sendToQueue,

    privacyContact: privacyApi.contact,

    // Ask to join. The person's calls work signed out. The request's cookie is
    // HttpOnly and the browser's own business: nothing about the request is kept here.
    joinCanAsk: joinApi.canAsk,
    async joinAsk(code: string, input: JoinInput): Promise<JoinState> {
      await joinApi.ask(code, input)
      // The 202 carries the state, but the status call is the one place that reads it.
      // If it fails the request still exists, and waiting is the honest answer.
      return joinApi.status(code).catch((): JoinState => 'pending')
    },
    joinStatus: joinApi.status,
    async joinContinue() {
      const me = toMe(await joinApi.claim<MeResponse>())
      await signedIn(me, state.guestLanguage)
    },

    joinAsking: joinApi.asking,
    turnOnJoinLink: (projectId: string) => copyLink(() => joinApi.turnOn(projectId), clipboard()),
    turnOffJoinLink: joinApi.turnOff,
    renewJoinLink: (projectId: string) => copyLink(() => joinApi.renew(projectId), clipboard()),
    listJoinRequests: joinApi.listRequests,
    approveJoinRequest: joinApi.approve,
    rejectJoinRequest: joinApi.reject,

    // Local state is cleared only when the server confirms (204) or says nobody is
    // signed in (401). Otherwise the person stays signed in and is told.
    async signOut() {
      // Read first: a 401 has already signed the person out by the time it is caught.
      const userId = state.me?.id
      set({ actionError: null })
      try {
        await api.post('/auth/sign-out')
      } catch (failure) {
        if (state.me && state.me.id !== userId) return
        if (!(failure instanceof ApiError && failure.status === 401)) {
          set({ actionError: failure instanceof ApiError ? failure.key : 'generic' })
          return
        }
      }
      resetIdentity()
      // Signing out on purpose also removes what was typed and not sent (a session that just ends keeps it).
      if (userId) forgetUnsent(userId, storage)
      set(signedOutState('signedOutByYou'))
      options.announceChange?.()
    },
  }
}

export type ApiSession = ReturnType<typeof createApiSession>
