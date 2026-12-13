// The API data source for React: it connects the session in apiSession.ts to the
// Store every screen reads.
import { useEffect, useSyncExternalStore, type ReactNode } from 'react'
import { createApiSession, type ApiSession } from './apiSession'
import { StoreContext, type Store } from './context'

// One session for the page's life, made when the provider first draws.
let shared: ApiSession | undefined
let channel: BroadcastChannel | undefined
function getSession(): ApiSession {
  shared ??= createApiSession({
    storage: window.localStorage,
    browserLanguages: window.navigator.languages,
    announceChange: () => channel?.postMessage('changed'),
  })
  return shared
}

export function ApiProvider({ children }: { children: ReactNode }) {
  const session = getSession()
  const state = useSyncExternalStore(session.subscribe, session.getState)

  useEffect(() => {
    const check = () => {
      if (!document.hidden) void session.checkSession()
    }
    if ('BroadcastChannel' in window) {
      channel = new BroadcastChannel('idea-discovery-session')
      channel.onmessage = () => void session.sessionChanged()
    }
    window.addEventListener('focus', check)
    window.addEventListener('pageshow', check)
    document.addEventListener('visibilitychange', check)
    void session.start()
    return () => {
      window.removeEventListener('focus', check)
      window.removeEventListener('pageshow', check)
      document.removeEventListener('visibilitychange', check)
      channel?.close()
      channel = undefined
    }
  }, [session])

  const store: Store = {
    status: state.status,
    me: state.me,
    language: state.me ? state.me.uiLanguage : state.guestLanguage,
    setLanguage: session.setLanguage,
    setEmailNotifications: session.setEmailNotifications,
    languageSaves: state.languageSaves,
    projects: state.projects,
    projectsError: state.projectsError,
    retryStart: session.start,
    reloadProjects: session.loadProjects,
    notice: state.notice,
    actionError: state.actionError,
    requestLink: session.requestLink,
    redeem: session.redeem,
    signOut: session.signOut,
    createProject: session.createProject,
    saveProject: session.saveProject,
    getProject: session.getProject,
    uploadProjectImage: session.uploadProjectImage,
    removeProjectImage: session.removeProjectImage,
    projectImageUrl: session.projectImageUrl,
    loadRoom: session.loadRoom,
    loadIdea: session.loadIdea,
    listConversations: session.listConversations,
    readMessages: session.readMessages,
    postMessage: session.postMessage,
    finishConversation: session.finishConversation,
    startConversation: session.startConversation,
    setAiMode: session.setAiMode,
    setStage: session.setStage,
    setStayHighLevel: session.setStayHighLevel,
    listDrafts: session.listDrafts,
    askLead: session.askLead,
    approveDraft: session.approveDraft,
    rejectDraft: session.rejectDraft,
    redraftDraft: session.redraftDraft,
    invite: session.invite,
    listInvitations: session.listInvitations,
    revokeInvitation: session.revokeInvitation,
    copyInvitationLink: session.copyInvitationLink,
    copySignInLink: session.copySignInLink,
    listSessions: session.listSessions,
    endSession: session.endSession,
    removeMember: session.removeMember,
    deletePerson: session.deletePerson,
    deleteProject: session.deleteProject,
    askSummaryEditor: session.askSummaryEditor,
    listOutputDrafts: session.listOutputDrafts,
    approveOutputDraft: session.approveOutputDraft,
    rejectOutputDraft: session.rejectOutputDraft,
    getOutput: session.getOutput,
    saveOutput: session.saveOutput,
    loadSummary: session.loadSummary,
    reactToStatement: session.reactToStatement,
    clearReaction: session.clearReaction,
    addStatement: session.addStatement,
    confirmStatement: session.confirmStatement,
    editStatement: session.editStatement,
    removeStatement: session.removeStatement,
    listProposals: session.listProposals,
    askForProposals: session.askForProposals,
    approveProposal: session.approveProposal,
    rejectProposal: session.rejectProposal,
    listAgentRuns: session.listAgentRuns,
    askSpecialist: session.askSpecialist,
    sendRunToQueue: session.sendRunToQueue,
    privacyContact: session.privacyContact,
    joinCanAsk: session.joinCanAsk,
    joinAsk: session.joinAsk,
    joinStatus: session.joinStatus,
    joinContinue: session.joinContinue,
    joinAsking: session.joinAsking,
    turnOnJoinLink: session.turnOnJoinLink,
    turnOffJoinLink: session.turnOffJoinLink,
    renewJoinLink: session.renewJoinLink,
    listJoinRequests: session.listJoinRequests,
    approveJoinRequest: session.approveJoinRequest,
    rejectJoinRequest: session.rejectJoinRequest,
  }

  return <StoreContext.Provider value={store}>{children}</StoreContext.Provider>
}
