import type { LeadCommand } from './facilitator'
import type { Bilingual, JobFlowStep, Lang, Participant, StatementGroup, Text } from '../projects/types'
import type {
  AgentResult,
  AgentRole,
  AgentRunState,
  DraftableKind,
  DraftBasis,
  IdeaSnapshotContent,
  NextGuideContent,
  AiMode,
  ConversationStage,
  DraftFailure,
  Invitation,
  OutputKind,
  ProposalRun,
  QuestionOption,
  SavedOutput,
  SignInSession,
  SummarySource,
} from './context'

export interface Person extends Participant {
  // The room an owner belongs to. Burak and the assistant are in every room.
  roomId: string | null
  // The demo's simulated switch for "something is waiting for you" emails; on when absent.
  emailNotifications?: boolean
  // Burak deleted this account. The name is then empty: their kept messages read "Former participant".
  deleted?: boolean
}

// Stored as written. The translation is shown beneath for other readers.
export interface Written {
  lang: Lang
  text: string
  translation?: string
}

export interface Message extends Written {
  id: string
  authorId: string
  at: string
  scripted?: boolean
  // The options the assistant's message offers, as the API stores them.
  options?: QuestionOption[]
  // The option a person's message answers.
  answersOption?: string
}

export interface Reaction {
  personId: string
  kind: 'right' | 'notRight'
  correction?: Written
  // The version of the statement this answer was given to.
  version: number
}

// A summary statement in the demo, with what the API keeps: where it came from, who said it,
// its earlier wordings and who confirmed it.
export interface Statement {
  id: string
  group: StatementGroup
  text: Text
  reactions: Reaction[]
  source: SummarySource
  conversationNumber: number | null
  // Owners' ids.
  saidBy: string[]
  version: number
  // The wording of each earlier version, by version number.
  earlier: Record<number, Text>
  confirmedBy?: string
  confirmedAt?: string
  // Ids of the discussion messages it rests on. Only Burak's reads carry them.
  sources: string[]
}

// Who said it and the words it rests on, so Burak can check a job-flow proposal quickly.
export interface Source {
  saidBy: string
  quote: string
}

export interface MessageDraft extends Written {
  id: string
  kind: 'message'
  replyTo: string
  // Written for @Lead rather than for an owner's message.
  mention?: boolean
  // The options offered with the question.
  options?: Bilingual[]
  // Made from a specialist's suggested text (Send to my queue).
  fromSpecialist?: boolean
  // The facilitator command Burak asked with.
  command?: LeadCommand
  // The simulated run the assistant asked for before writing this draft.
  consult?: { runId: string; role: AgentRole }
}

export interface StatementProposal {
  id: string
  kind: 'statement'
  group: 'early' | 'open'
  text: Text
  // Set when this rewords an existing statement, or answers an open question,
  // instead of adding a new statement.
  replaces?: string
  // The messages it rests on, in the room's conversation, as the API's sources are.
  messageIds: string[]
  // The version of the replaced statement when the suggestion was written: a statement that has
  // changed since refuses the approval, as the API does.
  readVersion?: number
}

export interface JobFlowProposal {
  id: string
  kind: 'jobFlow'
  stepId: string
  who: Text
  what: Text
  // The part of the step that is still not known. It stays in the flow as a question.
  stillUnknown?: { who: Text; what: Text }
  // True when the step itself stays a question (a split into questions).
  unknown?: boolean
  // None when the change rests on what nobody has said yet.
  source?: Source
}

export type QueueItem = MessageDraft | StatementProposal | JobFlowProposal

// One conversation of a demo room: the same shape as the API's, with its messages.
export interface DemoConversation {
  number: number
  state: 'active' | 'finished'
  startedAt: string
  finishedAt: string | null
  aiMode: AiMode
  // Absent = "understanding".
  stage?: ConversationStage
  // Burak's "stay high-level" instruction (simulated in the demo).
  stayHighLevel?: boolean
  messages: Message[]
}

// A reply the demo's assistant posted by itself in Automatic mode: the demo's "published" draft.
export interface PostedReply {
  id: string
  conversationNumber: number
  messageId: string
  answersMessageId: string | null
  mention: boolean
}

// A simulated specialist run in the demo. Its sources come from the numbers its result cites.
export interface DemoAgentRun {
  id: string
  role: AgentRole
  // Asked by the assistant itself (its private consult before a draft); absent = asked by Burak.
  askedBy?: 'lead'
  // The topic, or for the Clarity Reviewer its facilitator focus (as the API stores it).
  purpose: string | null
  conversationNumber: number
  state: AgentRunState
  failureReason: DraftFailure | null
  // How many messages the conversation held when the run read it.
  readUpTo: number
  result: AgentResult | null
  createdAt: string
  updatedAt: string
  // The Summary Editor's: which output, and for a guide which conversation.
  output?: DraftableKind
  outputConversation?: number
}

// A Summary Editor draft in the demo, until it is approved or rejected.
export interface DemoOutputDraft extends DraftBasis {
  id: string
  output: DraftableKind
  conversationNumber: number | null
  content: IdeaSnapshotContent | NextGuideContent
  // The conversation its run read, how many messages that held, and the version it started from.
  readConversation: number
  readUpTo: number
  basedOn: number
  createdAt: string
}

// One saved version of an output Burak typed; the highest number is the current one.
export type DemoOutputs = { [K in OutputKind]: Array<SavedOutput<K>> }

export interface Room {
  // Oldest first. At most one is active.
  conversations: DemoConversation[]
  statements: Statement[]
  // The steps the idea page shows: the job flow's latest version, kept in step with `outputs`. The
  // queue's job-flow changes are made on these.
  jobFlow: JobFlowStep[]
  // Every version Burak saved of the idea page's job flow and similar businesses.
  outputs: DemoOutputs
  queue: QueueItem[]
  // The suggestions the demo's simulated run finds next, in order. The Lead's real run reads the
  // discussion; the demo has no reading, so what it finds is scripted here.
  suggestions: StatementProposal[]
  // The newest simulated run of summary suggestions; null before the first.
  proposalRun: ProposalRun | null
  posted: PostedReply[]
  // Simulated specialist runs, oldest first.
  agentRuns: DemoAgentRun[]
  // The Summary Editor's drafts that wait for Burak.
  outputDrafts: DemoOutputDraft[]
  // Index of the next scripted line.
  scriptIndex: number
}

// A person's place in a project (their name and role are on the person), with the
// sample email Burak's People screen shows.
export interface DemoMember {
  userId: string
  email: string
}

// The title and introduction of a project Burak created, or his edit of a sample one.
export interface DemoTexts {
  title: Bilingual
  intro: Bilingual
  // Burak's instructions for the AI; absent until he saves some (a sample's own are in its config).
  instructions?: Bilingual
  // The assistant's private consult switch; absent = off.
  leadMayConsult?: boolean
}

// A request to join, in the demo: the person's side (name, device) and Burak's decision.
export interface DemoJoinRequest {
  id: string
  projectId: string
  name: string
  uncheckedEmail: string | null
  device: string
  createdAt: string
  expiresAt: string
  state: 'pending' | 'approved' | 'rejected'
  // Set on approval: the new person, and how long the browser may still continue.
  userId?: string
  approvedUntil?: string
  claimed: boolean
}

export interface AppState {
  version: number
  seq: number
  // The demo opens signed out. "Try the demo" signs in as Burak.
  signedIn: boolean
  // The signed-out visitor's language choice.
  guestLanguage: Lang
  viewAs: string
  people: Record<string, Person>
  rooms: Record<string, Room>
  // Burak's project and people screens. A project he creates gets an empty room.
  created: string[]
  // Projects he deleted, so that a sample project stays gone.
  deletedProjects: string[]
  texts: Record<string, DemoTexts>
  members: Record<string, DemoMember[]>
  invitations: Record<string, Invitation[]>
  // Invented sample sign-ins, by person.
  sessions: Record<string, SignInSession[]>
  // Ask to join, both sides simulated. A project without an entry is switched off, with
  // its default code. `myJoinRequest` stands in for the browser's cookie.
  joinLinks: Record<string, { code: string; on: boolean }>
  joinRequests: DemoJoinRequest[]
  myJoinRequest: string | null
  // A project's image in the demo, as a data URL, by project id. See demoImage.ts.
  images: Record<string, { version: string; dataUrl: string }>
}
