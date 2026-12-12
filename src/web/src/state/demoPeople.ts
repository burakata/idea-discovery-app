// The demo's side of Burak's project and people screens: pure functions on the demo
// state, so their rules can be tested without React. Nothing is sent anywhere, the
// sign-ins are invented, and the sample links are labelled as samples. Only the demo
// build includes this file (it is imported by demoStore.tsx).
import { ApiError } from '../api/client'
import { projects } from '../projects'
import { emptyBilingual } from '../projects/types'
import { imageVersionOf } from './demoImage'
import type {
  Invitation,
  InviteInput,
  InviteOutcome,
  Member,
  ProjectDetails,
  ProjectDraft,
  SignInSession,
} from './context'
import type { AppState, DemoMember, DemoTexts, Person } from './types'

// The most invitation emails to one address in a day: the API's limit.
const MAX_INVITES_PER_ADDRESS_PER_DAY = 3
const DAY_MS = 24 * 60 * 60 * 1000
const INVITATION_LIFETIME_MS = 7 * DAY_MS
const SESSION_LIFETIME_MS = 30 * DAY_MS

// The one sample link every copy in the demo gives. It opens nothing.
export const SAMPLE_LINK = 'https://example.invalid/sample-sign-in-link-demo-only'

const normalise = (email: string) => email.trim().toLowerCase()
export const sampleEmail = (personId: string) => `${personId}@example.test`

// Sample sign-ins for one person: one still live, one ended.
export function sampleSessions(personId: string, now: Date): SignInSession[] {
  const ago = (ms: number) => new Date(now.getTime() - ms).toISOString()
  const started = now.getTime() - 2 * DAY_MS
  return [
    {
      id: `${personId}-s1`,
      createdAt: ago(2 * DAY_MS),
      lastSeenAt: ago(10 * 60 * 1000),
      expiresAt: new Date(started + SESSION_LIFETIME_MS).toISOString(),
      endedAt: null,
      device:
        'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36',
    },
    {
      id: `${personId}-s2`,
      createdAt: ago(9 * DAY_MS),
      lastSeenAt: ago(8 * DAY_MS),
      expiresAt: new Date(now.getTime() - 9 * DAY_MS + SESSION_LIFETIME_MS).toISOString(),
      endedAt: ago(8 * DAY_MS),
      device:
        'Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1',
    },
  ]
}

// What a fresh demo starts with: the sample projects' people, and sample sign-ins.
export function initialPeopleState(people: Record<string, Person>, now = new Date()) {
  const members: Record<string, DemoMember[]> = {}
  for (const project of projects) {
    members[project.id] = project.participants
      .filter((participant) => participant.role !== 'assistant')
      .map((participant) => ({ userId: participant.id, email: sampleEmail(participant.id) }))
  }
  const sessions: Record<string, SignInSession[]> = {}
  for (const person of Object.values(people)) {
    if (person.role !== 'assistant') sessions[person.id] = sampleSessions(person.id, now)
  }
  const texts: Record<string, DemoTexts> = {}
  const invitations: Record<string, Invitation[]> = {}
  const joinLinks: AppState['joinLinks'] = {}
  const joinRequests: AppState['joinRequests'] = []
  return { created: [] as string[], deletedProjects: [] as string[], texts, members, invitations, sessions, joinLinks, joinRequests, myJoinRequest: null, images: {} as AppState['images'] }
}

// A project's title and introduction: Burak's own text if he has set it, else the sample's.
export function textsOf(state: AppState, projectId: string): DemoTexts | undefined {
  if (state.deletedProjects.includes(projectId)) return undefined
  const own = state.texts[projectId]
  if (own) return own
  const sample = projects.find((project) => project.id === projectId)
  return sample ? { title: sample.name, intro: sample.intro } : undefined
}

export function projectIds(state: AppState): string[] {
  return [...projects.map((project) => project.id), ...state.created].filter((id) => !state.deletedProjects.includes(id))
}

export function newProjectId(state: AppState): string {
  return `new-${state.seq}`
}

export function createProject(state: AppState, id: string, draft: ProjectDraft): AppState {
  return {
    ...state,
    seq: state.seq + 1,
    created: [...state.created, id],
    texts: { ...state.texts, [id]: draft },
    // Like the real app: Burak is the first member.
    members: { ...state.members, [id]: [{ userId: 'burak', email: sampleEmail('burak') }] },
  }
}

export function saveProject(state: AppState, id: string, draft: ProjectDraft): AppState {
  // A draft without the field keeps the instructions already saved for the project.
  const instructions = draft.instructions ?? state.texts[id]?.instructions
  const leadMayConsult = draft.leadMayConsult ?? state.texts[id]?.leadMayConsult
  const saved: ProjectDraft = {
    ...draft,
    ...(instructions ? { instructions } : {}),
    ...(leadMayConsult === undefined ? {} : { leadMayConsult }),
  }
  return { ...state, texts: { ...state.texts, [id]: saved } }
}

export function detailsOf(state: AppState, projectId: string): ProjectDetails {
  const texts = textsOf(state, projectId)
  if (!texts) throw new ApiError(404, null)
  const members: Member[] = (state.members[projectId] ?? []).map((member) => {
    const person = state.people[member.userId]
    return {
      userId: member.userId,
      displayName: person.name,
      role: person.role === 'consultant' ? 'consultant' : 'owner',
      email: member.email,
    }
  })
  members.sort((a, b) => Number(b.role === 'consultant') - Number(a.role === 'consultant'))
  // Burak's own instructions if he has saved any, else the sample's, else none.
  const sample = projects.find((project) => project.id === projectId)
  const instructions = texts.instructions ?? sample?.aiInstructions ?? emptyBilingual()
  return {
    id: projectId, title: texts.title, intro: texts.intro, instructions, leadMayConsult: texts.leadMayConsult === true,
    imageVersion: imageVersionOf(state, projectId), members,
  }
}

export function invitationsOf(state: AppState, projectId: string): Invitation[] {
  if (!textsOf(state, projectId)) throw new ApiError(404, null)
  return [...(state.invitations[projectId] ?? [])].reverse()
}

// The API's rules for an invitation, on demo data: the same refusals and outcomes.
// Returns the outcome to show and the new state; throws the refusal otherwise.
export function invite(
  state: AppState,
  projectId: string,
  input: InviteInput,
  now = new Date(),
): { outcome: InviteOutcome; state: AppState } {
  if (!textsOf(state, projectId)) throw new ApiError(404, null)
  const email = normalise(input.email)
  const existing = Object.values(state.people).find(
    (person) => person.role !== 'assistant' && sampleEmail(person.id) === email,
  )
  if (existing?.role === 'consultant') throw new ApiError(409, 'cannot_invite_consultant')
  if (existing && (state.members[projectId] ?? []).some((member) => member.userId === existing.id)) {
    throw new ApiError(409, 'already_member')
  }
  const sent = (state.invitations[projectId] ?? []).filter((entry) => entry.email === email)
  if (sent.some((entry) => entry.state === 'open')) throw new ApiError(409, 'already_invited')
  const today = sent.filter((entry) => now.getTime() - new Date(entry.createdAt).getTime() < DAY_MS)
  if (today.length >= MAX_INVITES_PER_ADDRESS_PER_DAY) return { outcome: { kind: 'tryLater' }, state }

  if (existing) {
    // An existing account is added at once and keeps its own name.
    const room = projects.some((project) => project.id === projectId) && existing.roomId === null
    return {
      outcome: { kind: 'added', displayName: existing.name },
      state: {
        ...state,
        members: {
          ...state.members,
          [projectId]: [...(state.members[projectId] ?? []), { userId: existing.id, email }],
        },
        people: room ? { ...state.people, [existing.id]: { ...existing, roomId: projectId } } : state.people,
      },
    }
  }
  const invitation: Invitation = {
    id: `inv-${state.seq}`,
    email,
    displayName: input.displayName.trim(),
    language: input.language,
    state: 'open',
    createdAt: now.toISOString(),
    expiresAt: new Date(now.getTime() + INVITATION_LIFETIME_MS).toISOString(),
  }
  return {
    outcome: { kind: 'invited' },
    state: {
      ...state,
      seq: state.seq + 1,
      invitations: { ...state.invitations, [projectId]: [...(state.invitations[projectId] ?? []), invitation] },
    },
  }
}

function findInvitation(state: AppState, invitationId: string) {
  for (const [projectId, list] of Object.entries(state.invitations)) {
    const invitation = list.find((entry) => entry.id === invitationId)
    if (invitation) return { projectId, invitation }
  }
  throw new ApiError(404, null)
}

export function revokeInvitation(state: AppState, invitationId: string): AppState {
  const { projectId, invitation } = findInvitation(state, invitationId)
  if (invitation.state !== 'open') throw new ApiError(409, 'invitation_not_open')
  return {
    ...state,
    invitations: {
      ...state.invitations,
      [projectId]: state.invitations[projectId].map((entry) =>
        entry.id === invitationId ? { ...entry, state: 'revoked' } : entry,
      ),
    },
  }
}

// Like the API, a link can only be copied for an invitation that is still open.
export function checkInvitationOpen(state: AppState, invitationId: string): void {
  if (findInvitation(state, invitationId).invitation.state !== 'open') throw new ApiError(409, 'invitation_not_open')
}

export function sessionsOf(state: AppState, userId: string): SignInSession[] {
  if (!state.people[userId]) throw new ApiError(404, null)
  return state.sessions[userId] ?? []
}

export function endSession(state: AppState, sessionId: string, now = new Date()): AppState {
  const sessions: Record<string, SignInSession[]> = {}
  let found = false
  for (const [userId, list] of Object.entries(state.sessions)) {
    sessions[userId] = list.map((entry) => {
      if (entry.id !== sessionId) return entry
      found = true
      return entry.endedAt ? entry : { ...entry, endedAt: now.toISOString() }
    })
  }
  if (!found) throw new ApiError(404, null)
  return { ...state, sessions }
}

// Removing someone ends their access at once, as the API does: the membership,
// every sign-in of theirs, and their open invitations to this project.
export function removeMember(state: AppState, projectId: string, userId: string, now = new Date()): AppState {
  const member = (state.members[projectId] ?? []).find((entry) => entry.userId === userId)
  const person = state.people[userId]
  if (!member || !person) throw new ApiError(404, null)
  if (person.role === 'consultant') throw new ApiError(409, 'cannot_remove_consultant')
  const ended = (state.sessions[userId] ?? []).map((entry) =>
    entry.endedAt ? entry : { ...entry, endedAt: now.toISOString() },
  )
  return {
    ...state,
    members: { ...state.members, [projectId]: state.members[projectId].filter((entry) => entry.userId !== userId) },
    invitations: {
      ...state.invitations,
      [projectId]: (state.invitations[projectId] ?? []).map((entry) =>
        entry.state === 'open' && entry.email === normalise(member.email) ? { ...entry, state: 'revoked' } : entry,
      ),
    },
    sessions: { ...state.sessions, [userId]: ended },
    people: person.roomId === projectId ? { ...state.people, [userId]: { ...person, roomId: null } } : state.people,
  }
}

const without = <T>(record: Record<string, T>, key: string): Record<string, T> =>
  Object.fromEntries(Object.entries(record).filter(([id]) => id !== key))

const requireName = (typed: string, names: string[]) => {
  const name = typed.trim()
  if (!name || !names.some((entry) => entry.trim() === name)) throw new ApiError(400, 'name_mismatch')
}

// Burak's "Delete account", on demo data. The API's rules: their access and personal data go;
// their messages stay, with no name, unless he asks for them to go too.
export function deletePerson(state: AppState, userId: string, confirmName: string, withMessages: boolean): AppState {
  const person = state.people[userId]
  if (!person || person.role === 'assistant' || person.deleted) throw new ApiError(404, null)
  if (person.role === 'consultant') throw new ApiError(409, 'cannot_delete_consultant')
  requireName(confirmName, [person.name])
  const email = sampleEmail(userId)

  const rooms: AppState['rooms'] = {}
  for (const [projectId, room] of Object.entries(state.rooms)) {
    const wrote = room.conversations.some((entry) => entry.messages.some((message) => message.authorId === userId))
    const wasMember = (state.members[projectId] ?? []).some((member) => member.userId === userId)
    const reacted = room.statements.some((statement) => statement.reactions.some((r) => r.personId === userId))
    if (!wrote && !wasMember && !reacted) {
      rooms[projectId] = room
      continue
    }
    rooms[projectId] = {
      ...room,
      conversations: withMessages
        ? room.conversations.map((entry) => ({
            ...entry,
            messages: entry.messages.filter((message) => message.authorId !== userId),
          }))
        : room.conversations,
      statements: room.statements.map((statement) => ({
        ...statement,
        reactions: statement.reactions.filter((r) => r.personId !== userId),
        saidBy: statement.saidBy.filter((id) => id !== userId),
      })),
      // What waits for Burak may restate the person: it goes. A message draft goes when their messages do.
      queue: room.queue.filter(
        (item) => item.kind === 'jobFlow' || (item.kind === 'message' && !(withMessages && wrote)),
      ),
      suggestions: [],
      proposalRun: null,
      agentRuns: [],
    }
  }

  return {
    ...state,
    rooms,
    // The entry stays, blank, so nothing that points at it breaks.
    people: { ...state.people, [userId]: { ...person, name: '', roomId: null, deleted: true } },
    members: Object.fromEntries(
      Object.entries(state.members).map(([projectId, list]) => [projectId, list.filter((m) => m.userId !== userId)]),
    ),
    invitations: Object.fromEntries(
      Object.entries(state.invitations).map(([projectId, list]) => [projectId, list.filter((i) => i.email !== email)]),
    ),
    sessions: without(state.sessions, userId),
    joinRequests: state.joinRequests.filter((request) => request.userId !== userId),
  }
}

// Burak's "Delete project", on demo data: the project and everything in it. The people stay.
export function deleteProject(state: AppState, projectId: string, confirmName: string): AppState {
  const texts = textsOf(state, projectId)
  if (!texts) throw new ApiError(404, null)
  requireName(confirmName, Object.values(texts.title))
  return {
    ...state,
    deletedProjects: [...state.deletedProjects, projectId],
    created: state.created.filter((id) => id !== projectId),
    rooms: without(state.rooms, projectId),
    texts: without(state.texts, projectId),
    members: without(state.members, projectId),
    invitations: without(state.invitations, projectId),
    joinLinks: without(state.joinLinks, projectId),
    joinRequests: state.joinRequests.filter((request) => request.projectId !== projectId),
    images: without(state.images, projectId),
    people: Object.fromEntries(
      Object.entries(state.people).map(([id, person]) => [
        id,
        person.roomId === projectId ? { ...person, roomId: null } : person,
      ]),
    ),
  }
}
