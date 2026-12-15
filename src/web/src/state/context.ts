import { createContext, useContext } from 'react'
import type { ErrorKey } from '../api/client'
import type { Lang } from '../languages'
import type { Bilingual, JobFlowStep, SimilarBusiness, Text } from '../projects/types'
import type { LeadCommand, ReviewerFocus } from './facilitator'
import type { Statement } from './types'

// Who is signed in. The same in both builds.
export interface Me {
  id: string
  displayName: string
  uiLanguage: Lang
  isConsultant: boolean
  // The switch for "something is waiting for you" emails; on unless the person turned it off.
  emailNotifications: boolean
}

// `unreachable`: the server could not say who is signed in (API build only).
export type SessionStatus = 'checking' | 'signedOut' | 'signedIn' | 'unreachable'

// A neutral message shown on the home or the list after the app moved the person there.
export type NoticeKey = 'signedOut' | 'signedOutByYou' | 'projectGone'

// One project in the person's list. Every card opens the project's room.
export interface ProjectCard {
  id: string
  title: Text
  lead?: Text
}

// Burak's project form: every language in languages.ts, so no language is named here.
export interface ProjectDraft {
  title: Bilingual
  intro: Bilingual
  // Burak's instructions for the AI assistant. Left out = unchanged; Burak's screens only.
  instructions?: Bilingual
  // The assistant may privately ask one specialist before it drafts (Review mode only). Left out = unchanged.
  leadMayConsult?: boolean
}

export interface Member {
  userId: string
  displayName: string
  role: 'consultant' | 'owner'
  // Only Burak's screens get emails.
  email: string | null
}

export interface ProjectDetails extends ProjectDraft {
  id: string
  instructions: Bilingual
  leadMayConsult: boolean
  // Changes with every new image; null when the project has none.
  imageVersion: string | null
  members: Member[]
}

// A project's room (M1 PR 8a). Everyone in it sees the same, so members carry no email.
export interface RoomMember {
  userId: string
  displayName: string
  role: 'consultant' | 'owner'
}

// The AI assistant's mode in one conversation. Only Burak is told which; owners are told
// only whether the assistant is paused (Off).
export type AiMode = 'off' | 'review' | 'automatic'

// Where Burak says a conversation stands.
export type ConversationStage = 'understanding' | 'checkingUnderstanding' | 'readyForNext'

export interface ConversationSummary {
  number: number
  state: 'active' | 'finished'
  startedAt: string
  finishedAt: string | null
  // Burak's list only: the mode. Left out for owners, whatever else is sent.
  aiMode?: AiMode
  // True when the assistant is paused here (Off); left out otherwise. Owners see this alone.
  aiPaused?: true
  // Absent means understanding (the client drops it).
  stage?: Exclude<ConversationStage, 'understanding'>
  // The topic Burak chose for this conversation; left out when it has none. The questions
  // that go with it are his alone and are never in this list.
  topic?: Bilingual
  // Burak's list only: his "stay high-level" instruction is on in this conversation.
  stayHighLevel?: boolean
}

// A short multiple-choice question on one of the assistant's messages (R16). The given options
// have text in every language; "Something else" and "Not decided" are worded by the app.
export type OptionKind = 'given' | 'somethingElse' | 'notDecided'

export interface QuestionOption {
  id: string
  kind: OptionKind
  text: Bilingual | null
}

// One person's newest answer: their own message, linked to an option. Never a decision.
export interface QuestionAnswer {
  authorId: string
  authorName: string
  optionId: string
  messageId: string
}

export interface MessageQuestion {
  options: QuestionOption[]
  // Oldest first, one per person. There are no counts.
  answers: QuestionAnswer[]
}

// One message of a conversation, the same in both builds. The AI assistant's messages have
// the role `assistant` and no name; `tag` comes only from the demo's scripted assistant.
// A writer who has left the project has no role.
// `translation` is empty until real translations exist (M2).
export interface RoomMessage {
  id: string
  authorId: string
  authorName: string
  authorRole: 'consultant' | 'owner' | 'assistant' | null
  authorLeft: boolean
  text: string
  language: Lang
  translation: string | null
  createdAt: string
  tag?: 'scripted'
  // On the assistant's message that offers options.
  question?: MessageQuestion
  // On a person's message that answers one: the option's id.
  answersOption?: string
}

// New messages after a cursor, which is opaque: pass it back to read what follows. `updated`
// holds messages already read that have a translation (or a corrected language) since.
export interface MessagePage {
  messages: RoomMessage[]
  updated?: RoomMessage[]
  // A deletion changed earlier messages. This page replaces the conversation so far.
  reset?: boolean
  cursor: string
}

// What the idea page and the shared summary show. The API has none of it until M3, so
// its lists are always empty; the demo fills them for the sample project.
// A type, not an interface, so the A16 test can read it as a plain record of lists.
export type IdeaContent = {
  jobFlow: JobFlowStep[]
  // "What we understand so far": the idea snapshot's one paragraph, or nothing before there is one.
  understanding: Text[]
  openQuestions: Text[]
  similarBusinesses: SimilarBusiness[]
  statements: Statement[]
}

// What Burak types for the idea page, one version at a time (the API's outputs, PRD section 9).
// Every text is in every language; the API refuses anything less (OutputContent.cs).
export interface JobFlowContent {
  steps: Array<{ who: Bilingual; what: Bilingual; unknown: boolean; icon: JobFlowStep['icon'] }>
}
export interface SimilarBusinessesContent {
  cards: Array<{ label: Bilingual; how: Bilingual; url?: string }>
}
// A short paragraph about the idea. Empty in every language = removed.
export interface IdeaSnapshotContent {
  text: Bilingual
}
// What the next (or active) conversation is about. An empty topic with no questions = removed.
// Owners see the topic only.
export interface NextGuideContent {
  conversationNumber: number
  topic: Bilingual
  questions: Bilingual[]
}
export interface OutputContents {
  jobFlow: JobFlowContent
  similarBusinesses: SimilarBusinessesContent
  ideaSnapshot: IdeaSnapshotContent
  nextGuide: NextGuideContent
}
export type OutputKind = keyof OutputContents
// The latest saved version of one output.
export interface SavedOutput<K extends OutputKind = OutputKind> {
  number: number
  content: OutputContents[K]
  createdAt: string
}

// What the idea page shows, read by that page alone: the room itself carries none of it.
export type IdeaPageContent = Omit<IdeaContent, 'statements'> & {
  // Whether the shared summary holds any statement, for the print version's link.
  hasStatements: boolean
}

export interface Room {
  id: string
  title: Bilingual
  intro: Bilingual
  imageVersion: string | null
  members: RoomMember[]
  conversations: ConversationSummary[]
  content: IdeaContent
}

export type InvitationState ='open' | 'accepted' | 'revoked' | 'expired'

export interface Invitation {
  id: string
  email: string
  displayName: string
  language: Lang
  state: InvitationState
  createdAt: string
  expiresAt: string
}

export interface SignInSession {
  id: string
  createdAt: string
  lastSeenAt: string | null
  expiresAt: string
  endedAt: string | null
  device: string | null
}

export interface InviteInput {
  email: string
  displayName: string
  language: Lang
}

// The three things that can come back from an invitation. The other refusals
// (already a member, already invited, your own address) are errors.
export type InviteOutcome =
  | { kind: 'invited' }
  | { kind: 'added'; displayName: string }
  | { kind: 'tryLater' }

// Ask to join (M1 PR 7c). The state of one request, as the person who asked sees it.
// "expired": this browser's request for this link has run out. "none": this browser holds no
// request for this link (none at all, one for another link, or one already used); the answer
// is the same for all three, so it reveals nothing.
export type JoinState = 'pending' | 'approved' | 'rejected' | 'expired' | 'none'

export interface JoinInput {
  name: string
  // Optional, unchecked, and only for Burak to recognise the person. Never used to send anything.
  email: string
}

// One waiting request, as Burak sees it.
export interface JoinRequest {
  id: string
  name: string
  uncheckedEmail: string | null
  device: string | null
  createdAt: string
  expiresAt: string
  nameMatchesMember: boolean
}

// One draft of the AI assistant's, as Burak sees it in his queue (M2a). Owners never get one.
// `queued` and `drafting` are being written; `ready` waits for Burak; `no_reply` means the
// assistant found nothing worth asking; `closed` is a draft a redraft replaced.
// `published` is a draft posted automatically in Automatic mode: it needs nothing from Burak.
export type DraftState =
  | 'queued'
  | 'drafting'
  | 'ready'
  | 'no_reply'
  | 'failed'
  | 'approved'
  | 'rejected'
  | 'closed'
  | 'published'
export type DraftFailure = 'cap_reached' | 'error' | 'timeout' | 'invalid_output' | 'max_tokens'

export interface Draft {
  id: string
  conversationNumber: number
  state: DraftState
  text: string
  // The options offered with the question, when there are any.
  options?: Bilingual[]
  language: Lang
  // The assistant wrote it for an owner's message, Burak asked for it, or someone wrote @Lead.
  trigger: 'owner_message' | 'consultant' | 'mention' | 'specialist'
  // The facilitator command Burak asked with; null for every other draft.
  command?: LeadCommand | null
  // The message this draft answers; null when Burak asked.
  answersMessageId: string | null
  // The discussion has moved on since the draft was written.
  stale: boolean
  failureReason: DraftFailure | null
  // Only the demo's scripted drafts carry the same text in the other language.
  translation: string | null
  // The specialist the assistant privately consulted before writing this draft; its run is in the activity.
  consult?: { runId: string; role: AgentRole }
  createdAt: string
}

// The shared summary (milestone 3 part 1), the same in both builds. Burak types each statement
// in every language; nothing is translated by machine. Owners react to Early interpretations
// only; Burak confirms, edits, removes and adds.
export type SummaryGroup = 'confirmed' | 'early' | 'open'
export type SummarySource = 'discussion' | 'inPerson' | 'onPaper'
export type SummaryKind = 'right' | 'notRight'

// A person named on a statement or a reaction. `left` is true once they are no longer in the project.
export interface SummaryPerson {
  id: string
  name: string
  left: boolean
}

export interface SummaryReaction {
  person: SummaryPerson
  kind: SummaryKind
  // The API includes when this answer last changed. The demo has no translation worker.
  updatedAt?: string
  // Shown as written: its translation comes later.
  // `translation` is in the reader's language, when there is one (the server adds it later).
  correction: { text: string; language: Lang; translation?: string } | null
  // The wording this answer was given to, when the statement has been reworded since.
  earlierText: Bilingual | null
}

export interface SummaryStatement {
  id: string
  group: SummaryGroup
  text: Bilingual
  source: SummarySource
  // The conversation it was added in; null when the project had none.
  conversationNumber: number | null
  saidBy: SummaryPerson[]
  version: number
  confirmedByName: string | null
  confirmedAt: string | null
  reactions: SummaryReaction[]
  // The discussion messages it rests on. Burak's reads only; an owner's never carry the field.
  sources?: SourceMessage[]
}

// One message a statement or a suggestion rests on, as written, with its translation into the
// reader's language when there is one. Burak's only.
export interface SourceMessage {
  messageId: string
  conversationNumber: number
  // Its place in the conversation, 1-based.
  number: number
  authorName: string
  authorRole: 'owner' | 'consultant' | 'former participant'
  authorLeft: boolean
  text: string
  language: Lang
  createdAt: string
  translation: string | null
}

// The Lead's suggestions for the shared summary, all Burak's. A suggestion is never shown to
// owners and never confirms anything: Burak approves it, with or without his own edit, and
// only then is it a statement.
export type ProposalRunState = 'queued' | 'drafting' | 'done' | 'failed'

export interface ProposalRun {
  id: string
  state: ProposalRunState
  failureReason: DraftFailure | null
  conversationNumber: number
  createdAt: string
}

export interface SummaryProposal {
  id: string
  // Adds a statement, or rewords the one named by `statementId`.
  action: 'add' | 'reword'
  group: 'early' | 'open'
  text: Bilingual
  statementId: string | null
  // That statement's wording now, for a reword.
  statementText: Bilingual | null
  // A person wrote in the conversation after the run read it.
  stale: boolean
  sources: SourceMessage[]
}

// The newest run (null before the first) and the suggestions that wait, oldest first.
export interface ProposalList {
  run: ProposalRun | null
  proposals: SummaryProposal[]
}

// What Burak changes on approving; what he leaves out goes as the Lead wrote it.
export interface ProposalEdit {
  text?: Bilingual
  group?: 'early' | 'open'
}

// The private specialists, all Burak's (PR 3 of track A): the Clarity Reviewer reads the
// discussion and says what is unclear; the Domain Specialist gives general background on a topic
// Burak names. A run is never shown to owners, and what it suggests reaches them only when Burak
// sends it to his queue and approves it there. Every text is model text: shown as plain text.
export type AgentRole = 'clarity_reviewer' | 'domain_specialist' | 'summary_editor' | 'visual_mapper'
export type AgentRunState = ProposalRunState

export interface ReviewerResult {
  role: 'clarity_reviewer'
  finding: string
  // The messages that show it, by their place in the conversation.
  evidence: { message: number; point: string }[]
  ambiguity: { kind: 'disagreement' | 'exception' | 'own_correction' | 'background'; text: string } | null
  interviewerIssue: string | null
  nextAction: { kind: 'question' | 'recap' | 'acknowledge' | 'none'; text: string | null; language: Lang | null; when: 'now' | 'later' }
  why: string
  caution: string | null
}

export interface SpecialistResult {
  role: 'domain_specialist'
  explanation: string
  question: string
  language: Lang
}

// The outputs the AI drafts: the Summary Editor the snapshot and the next guide, the Visual Mapper
// the job flow, the Domain Specialist the comparison (similar businesses).
export type DraftableKind = OutputKind
export type DraftContent = OutputContents[OutputKind]

// What a draft rests on, for Burak only: said (by message number), inferred and still open.
export interface DraftBasis {
  said: { message: number; point: string }[]
  inferred: string[]
  open: string[]
}

// A finished run that drafted an output, whichever role wrote it.
export interface DraftResult extends DraftBasis {
  role: 'draft'
  output: DraftableKind
  content: DraftContent
}

export type AgentResult = ReviewerResult | SpecialistResult | DraftResult

// A draft of an output that waits for Burak: owners see none of it until he approves it.
export interface OutputDraft extends DraftBasis {
  id: string
  output: DraftableKind
  // The guide's conversation; null for the snapshot.
  conversationNumber: number | null
  content: DraftContent
  sources: AgentSource[]
  // Why it may be out of date.
  newMessages: boolean
  newerVersion: boolean
  createdAt: string
}

// A message a result cites: as written, with who wrote it.
export interface AgentSource {
  number: number
  writer: string
  role: 'owner' | 'consultant' | 'assistant' | 'former participant'
  text: string
}

export interface AgentRun {
  id: string
  role: AgentRole
  // Who asked: Burak, or the assistant itself (its private consult before a draft).
  askedBy: 'consultant' | 'lead'
  // The Domain Specialist's topic; null for the reviewer.
  purpose: string | null
  // What the Summary Editor was asked to draft, and for a guide which conversation.
  output?: DraftableKind | null
  outputConversation?: number | null
  // The Clarity Reviewer's focus when Burak asked with one; null otherwise.
  focus?: ReviewerFocus | null
  conversationNumber: number
  state: AgentRunState
  failureReason: DraftFailure | null
  // A person wrote in the conversation after the run read it.
  stale: boolean
  // What the run read: messages firstMessage to lastMessage, `leftOut` older ones left out.
  context: {
    firstMessage: number
    lastMessage: number
    leftOut: number
    summaryIncluded: boolean
    instructionsVersion: number | null
  }
  // Only a finished run has one.
  result: AgentResult | null
  sources: AgentSource[]
  createdAt: string
  updatedAt: string
}

// What Burak writes when he adds a statement, or changes one. On an edit `group` and `saidBy`
// may be left out (the statement keeps them); a Confirmed statement never takes a `group`.
export interface SummaryInput {
  text: Bilingual
  group?: 'early' | 'open'
  source: SummarySource
  saidBy?: string[]
}

// A copied link goes to the clipboard and nowhere else. Only when the clipboard
// is unavailable does the link come back, once, to be shown in the open dialog.
export type CopyResult = { copied: true } | { copied: false; link: string }

// Who the privacy notice names as responsible and how to reach them. Empty text means
// the server did not say.
export interface PrivacyContact {
  name: string
  email: string
}

// What every screen sees. Two implementations sit behind it: the demo (seed data,
// local storage, simulated sign-in) and the API. Screens never know which.
export interface Store {
  status: SessionStatus
  me: Me | null
  // The language the app shows: the account's when signed in, the visitor's choice otherwise.
  language: Lang
  setLanguage: (lang: Lang) => void
  // Turns the "something is waiting for you" emails on or off for the signed-in person. In the demo it is simulated.
  setEmailNotifications: (enabled: boolean) => void
  // Counts the language changes the server has saved (API build only). The discussion reads
  // its messages again when it changes, so translations match the new language.
  languageSaves?: number
  // The projects the signed-in person belongs to; null until they have loaded.
  projects: ProjectCard[] | null
  // Set when the list could not be loaded, so the screen does not claim there are no projects.
  projectsError: ErrorKey | null
  // API build only: asks again who is signed in, and reads the project list again.
  retryStart?: () => Promise<void>
  reloadProjects?: () => Promise<void>
  // Kept until the next sign-in, sign-out or list reload.
  notice: NoticeKey | null
  // An action that failed and left the person where they were, such as a sign-out that did not go through.
  actionError: ErrorKey | null
  // Never says whether the email is known. Throws an ApiError only when the request did not
  // get through (no answer, too many tries, a server fault).
  requestLink: (email: string, destination?: string) => Promise<void>
  // The link and its optional code may be used just once between them.
  // `chosenLanguage` is set only if the person changed the switch on the sign-in page.
  redeem: (credential: string | { email: string; code: string } | null, chosenLanguage: Lang | null) => Promise<void>
  signOut: () => Promise<void>
  // A project's room, for the idea page and the shared summary (M1 PR 8a). Throws an
  // ApiError: a 404 when the project is gone or the person is not in it.
  loadRoom: (projectId: string, visit?: 'room' | 'management') => Promise<Room>
  // The idea page's own content (job flow, similar businesses, what is still unclear, and the
  // understanding). A failed read throws an ApiError; the page says so and never shows an empty one.
  loadIdea: (projectId: string, summary?: SummaryStatement[]) => Promise<IdeaPageContent>
  // The discussion (M1 PR 8b). Refusals throw an ApiError; the screens show text for its `key`.
  // Without a cursor, readMessages gives the whole conversation. Only Burak may finish or start.
  listConversations: (projectId: string) => Promise<ConversationSummary[]>
  readMessages: (projectId: string, number: number, cursor?: string) => Promise<MessagePage>
  // Posts to the named conversation only: 409 when it is no longer the active one.
  // `answersOption` links the message to an option of a question in that conversation.
  postMessage: (projectId: string, number: number, text: string, answersOption?: string) => Promise<RoomMessage>
  finishConversation: (projectId: string) => Promise<void>
  startConversation: (projectId: string) => Promise<ConversationSummary>
  // Burak sets the AI mode of the active conversation. 409 when it is no longer active.
  setAiMode: (projectId: string, number: number, mode: AiMode) => Promise<void>
  // Burak sets the stage of the active conversation. 409 when it is no longer active.
  setStage: (projectId: string, number: number, stage: ConversationStage) => Promise<void>
  // Burak turns "stay high-level" on or off for the active conversation. 409 when it is no longer active.
  setStayHighLevel: (projectId: string, number: number, on: boolean) => Promise<void>

  // Burak's project and people actions (M1 PR 7b). They throw an ApiError when the
  // call is refused; the screens show text for its `consultantKey`. Both
  // implementations reload the project list after a change to it.
  createProject: (draft: ProjectDraft) => Promise<string>
  saveProject: (id: string, draft: ProjectDraft) => Promise<void>
  getProject: (id: string) => Promise<ProjectDetails>
  // The project image (M1 PR 8c). Only Burak sets or removes it; members see it on the idea
  // page. Upload returns the new version; refusals throw an ApiError. `projectImageUrl` is
  // the address to show, the demo's data URL in the demo.
  uploadProjectImage: (projectId: string, file: File) => Promise<string>
  removeProjectImage: (projectId: string) => Promise<void>
  projectImageUrl: (projectId: string, version: string) => string
  invite: (projectId: string, input: InviteInput) => Promise<InviteOutcome>
  listInvitations: (projectId: string) => Promise<Invitation[]>
  revokeInvitation: (invitationId: string) => Promise<void>
  copyInvitationLink: (invitationId: string) => Promise<CopyResult>
  copySignInLink: (userId: string) => Promise<CopyResult>
  listSessions: (userId: string) => Promise<SignInSession[]>
  endSession: (sessionId: string) => Promise<void>
  removeMember: (projectId: string, userId: string) => Promise<void>
  // Burak deletes a person's account, or a project with everything in it. `confirmName` is the
  // name he typed (the person's, or the project's title in any language). False when it is
  // deleted but the server could not yet rewrite its database file.
  deletePerson: (userId: string, confirmName: string, withMessages: boolean) => Promise<boolean>
  deleteProject: (projectId: string, confirmName: string) => Promise<boolean>

  // Ask to join, the person's side (M1 PR 7c). All work signed out and throw an
  // ApiError when refused; the screens show text for its `key`. Nothing of the
  // project is ever returned: only whether asking is open, and this browser's own request.
  joinCanAsk: (code: string) => Promise<boolean>
  joinAsk: (code: string, input: JoinInput) => Promise<JoinState>
  // With the link's code, a request made on another project's link reads as "expired":
  // this page shows only what belongs to this link.
  joinStatus: (code?: string) => Promise<JoinState>
  // Completes sign-in once the request is approved, then the project list loads.
  joinContinue: () => Promise<void>
  // Ask to join, Burak's side. The link actions copy it and return it only if the clipboard refuses.
  joinAsking: (projectId: string) => Promise<boolean>
  turnOnJoinLink: (projectId: string) => Promise<CopyResult>
  turnOffJoinLink: (projectId: string) => Promise<void>
  renewJoinLink: (projectId: string) => Promise<CopyResult>
  listJoinRequests: (projectId: string) => Promise<JoinRequest[]>
  // Returns the name the person was given.
  approveJoinRequest: (requestId: string, displayName?: string) => Promise<string>
  rejectJoinRequest: (requestId: string) => Promise<void>

  // The AI assistant's drafts, all Burak's (M2a); a refusal throws an ApiError and the screens
  // show text for its `consultantKey`. The list is newest first and holds the active
  // conversation's only. After a 409 the screen reads the list again.
  listDrafts: (projectId: string) => Promise<Draft[]>
  // Asks for a draft in the conversation, with one of Burak's facilitator commands or none. The draft then
  // shows in the list.
  askLead: (projectId: string, number: number, command?: LeadCommand) => Promise<void>
  // `text` is Burak's edit; without it the draft goes out as written. `options` left out keeps the
  // draft's; null or an empty list posts a plain question; a list is Burak's edit.
  approveDraft: (projectId: string, draftId: string, text?: string, options?: Bilingual[] | null) => Promise<void>
  rejectDraft: (projectId: string, draftId: string) => Promise<void>
  redraftDraft: (projectId: string, draftId: string) => Promise<void>

  // The shared summary. A refusal throws an ApiError: the screens show text for its `key` (an
  // owner) or `consultantKey` (Burak). Every change returns the statement as it now stands.
  loadSummary: (projectId: string) => Promise<SummaryStatement[]>
  // Owners only, and only on an Early statement. `correction` goes with "not right" only.
  reactToStatement: (
    projectId: string,
    statementId: string,
    version: number,
    kind: SummaryKind,
    correction?: string,
  ) => Promise<SummaryStatement>
  clearReaction: (projectId: string, statementId: string, version: number) => Promise<SummaryStatement>
  // Burak only.
  addStatement: (projectId: string, input: SummaryInput) => Promise<SummaryStatement>
  confirmStatement: (projectId: string, statementId: string) => Promise<SummaryStatement>
  editStatement: (projectId: string, statementId: string, input: SummaryInput) => Promise<SummaryStatement>
  removeStatement: (projectId: string, statementId: string) => Promise<void>

  // The Lead's suggestions for the summary, Burak's alone. A refusal throws an ApiError; the
  // screens show text for its `consultantKey`. After a 409 the screen reads the list again.
  listProposals: (projectId: string) => Promise<ProposalList>
  // Asks for a run. It works in every AI mode; the run then shows in the list.
  askForProposals: (projectId: string) => Promise<void>
  // Returns the statement that came of it. It is never Confirmed.
  approveProposal: (projectId: string, proposalId: string, edit?: ProposalEdit) => Promise<SummaryStatement>
  rejectProposal: (projectId: string, proposalId: string) => Promise<void>

  // The private specialists, Burak's alone, newest run first. A refusal throws an ApiError; the
  // screens show text for its `consultantKey`. `topic` goes with the Domain Specialist only.
  listAgentRuns: (projectId: string) => Promise<AgentRun[]>
  // `focus` goes with the Clarity Reviewer only.
  askSpecialist: (projectId: string, role: AgentRole, topic?: string, focus?: ReviewerFocus) => Promise<void>
  // Turns a finished run's suggested text into a draft in the queue; it waits for Burak's approval.
  sendRunToQueue: (projectId: string, runId: string) => Promise<void>

  // The drafts of outputs, Burak's alone. Asking works in every AI mode; the run shows in
  // `listAgentRuns`. `conversation` goes with the next guide only.
  // `focus` goes with the comparison only.
  askSummaryEditor: (projectId: string, output: DraftableKind, conversation?: number, focus?: string) => Promise<void>
  listOutputDrafts: (projectId: string) => Promise<OutputDraft[]>
  // Approves the draft as Burak has it now: the new version owners read.
  approveOutputDraft: (projectId: string, draftId: string, content: DraftContent) => Promise<void>
  rejectOutputDraft: (projectId: string, draftId: string) => Promise<void>

  // What Burak types for the idea page and the next conversation, his alone. `getOutput` is the latest version
  // (null when nothing was saved); `saveOutput` makes a new version, or none when nothing changed, and
  // returns the latest. A refusal throws an ApiError; the screens show text for its `consultantKey`.
  // `conversation` asks for the next guide of that conversation.
  getOutput: <K extends OutputKind>(
    projectId: string,
    kind: K,
    conversation?: number,
  ) => Promise<SavedOutput<K> | null>
  saveOutput: <K extends OutputKind>(
    projectId: string,
    kind: K,
    content: OutputContents[K],
  ) => Promise<SavedOutput<K>>

  // The privacy notice's contact. Open to anyone, signed in or not; throws an ApiError
  // when it cannot be read. The demo answers with an invented sample.
  privacyContact: () => Promise<PrivacyContact>

  // Demo only: signs in as the sample consultant.
  demoSignIn?: () => void
}

export const StoreContext = createContext<Store | null>(null)

export function useStore(): Store {
  const store = useContext(StoreContext)
  if (!store) throw new Error('useStore must be used inside StoreProvider')
  return store
}
