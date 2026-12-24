# Idea Discovery Rooms

## What this is
A web app where a software consultant (Burak) and business owners clarify a
business idea together, helped by an AI assistant. Burak creates a project
for each idea and invites its people by email. Each project's room has three
sections: **The idea**, **Discussion** and **Shared summary**. The discussion
is the project's active conversation; Burak finishes it and starts the next,
and finished ones stay readable. Nobody needs to be online at the same moment.

The goal is to understand what the owners want to achieve and how they
imagine the business working. The AI helps clarify the idea; it never decides
what the business should be.

This is NOT the owners' business app. It only collects business requirements.
No technical details and no deep detail at this stage.

Read before planning: the Phase 1 PRD,
`docs/prd/Idea_Discovery_Rooms_Phase_1_PRD.md`
(the single source of scope), and @docs/design.md

## Users
- Business owners: non-technical, on phones and desktops. Any number of
  owners share one project. Some prefer English, some Turkish.
- Burak, the software consultant, the only one in Phase 1: sees everything,
  creates projects, approves what the AI sends, confirms the summary.
- AI assistants: one public Lead drafts questions, recaps and summary
  updates; private specialists answer only Burak or the Lead. Their prompts
  live in `prompts/` and are written from the AI Discovery Playbook v1.1 in
  `docs/playbook/`.

## Core rules
- **Burak approves first.** Each conversation has an AI mode: Off, Review
  (the default: nothing the AI writes reaches owners until Burak approves,
  edits or rejects it) or Automatic (chat replies go out selectively).
  Summary, job-flow and sketch changes always need approval.
- **Private stays private.** Owners never see drafts, specialist results,
  agent activity or Burak's private notes. The server enforces this, not the
  screens.
- **Nothing unconfirmed is shown as fact.** Every statement is Confirmed, an
  Early interpretation, or an Open question, and is labelled as such.
- **Owners react, Burak confirms.** Owners mark a statement "Right" or "Not
  right". Only Burak moves it to Confirmed.
- The assistant never asks owners about technology, platforms or features.
- Build Phase 1 only, as listed in the PRD. Anything else goes to the PRD's
  future feature register, not into code.

## Language
- English first. Each person can switch to Turkish (EN | TR). The switch
  changes the app's text and the language the AI uses with that person. It is
  per person and remembered.
- Messages are stored as written and never replaced. When a message is not in
  the reader's language, a translation is shown beneath the original.
- Every owner-facing string and all project content exist in both languages.
  English is the source; Turkish is added in the same change.
- English uses British spelling.
- Code, comments, commits and docs are English.

## Design
- Follow docs/design.md. It describes the look taken from the reference
  prototype in `docs/reference/`.
- Every screen is designed and checked at phone width (390px) and desktop
  width (1280px). Neither is an afterthought.
- Run the design-review skill before calling any screen finished.

## Content and prompts
- Each project's name, intro, job-flow steps, current understanding, similar
  businesses, participants and AI instructions are project data, in both
  languages. No project-specific text inside components, and nothing from one
  project becomes a default for another.
- In the prototype, project data still comes from config files in the code,
  and `prompts/idea-context.*.md` must not contradict the project config.
  Update them together. In the real build Burak enters project data in the
  app (PRD R01, R11).
- AI prompts live in `prompts/` and are loaded from the files at runtime.
  Never inline or duplicate them in code.
- Email texts live in `src/api/IdeaDiscovery.Api/Mail/Templates/`, one file
  per email and language, checked at startup. No language checks in code:
  one place knows the languages (docs/engineering.md Â§15).
- `docs/reference/` holds the earlier prototype, screenshots and the printed
  feedback document. Reference only; do not copy its code structure.

## Security (real build)
- The Claude API key stays on the server. Never in the browser, never
  committed.
- Read the model ID, the AI provider and the email service from
  configuration.
- Invitations and links copied by Burak stay single-use and time-limited.
  A returning member who requests an email can use its link or six-digit
  code. Using either spends both. Only the browser demo simulates sign-in.
  A bookmarked project path never grants access. Check membership on the server.

## Stack
- Client: React + Vite + TypeScript in `src/web`. One client, two data
  sources chosen at build time by `VITE_DATA_SOURCE`: `demo` (seed data,
  simulated sign-in and AI, local storage; GitHub Pages) and `api` (the real
  API; real deployments). The demo is never part of an `api` build.
- API: ASP.NET Core on .NET 10 in `src/api`, with EF Core and SQLite
  (migrations applied on startup). It alone calls the Claude API, through a
  provider adapter.
- Hosting: a small Hetzner cloud server in Helsinki, Finland (EU), running Docker. Email
  through Resend's free tier, behind a configurable adapter.

## Working style
- Every change runs through the dev-loop skill: it says when to plan, which
  subagents and skills to run, and how to verify and report. Principles for
  anyone writing or reviewing code: docs/engineering.md.
- The main session leads and does not write app code; the implementer
  subagent does, and the code-reviewer subagent reviews it.
- Work in small steps, one pull request each. Burak approves each plan; once
  he has, move on to the plan's next pull request without asking. New plans
  and product decisions wait for his yes. Merging depends on the risk:
  dev-loop, "Merging".
- Ask Burak when a requirement is unclear instead of assuming. Put decisions
  to him one at a time, with a recommendation.
- Record every product or technical decision in docs/decisions.md.

## Commands
The client runs as the demo (see PROTOTYPE.md) or against the API. Signing
in and out, the project list, Burak's project screens (his instructions for the AI are on the project form, and the Lead and the summary read them) and people screens and
asking to join work against the API, and so do the room's idea page and
shared summary (owners' answers, Burak's add, confirm, edit and remove, and the sources under a statement), and the discussion (conversations, messages that update
by polling, Burak finishing and starting conversations, the participants), and so
does Burak's queue of the Lead's drafts (approve, edit, reject, regenerate, and asking the
Lead for one), and the Lead's summary suggestions on the same queue (ask, read with their sources,
approve with or without an edit, reject); only Burak's private notes are demo-only. The API in `src/api` answers under `/api` (and
at its root) and has deny-by-default access, a health endpoint, the M1 database, sign-in
with one-time links, optional emailed codes and server-side sessions (`/auth/*`, `/consultant/*`),
asking to join (`/join/*`), projects and members (`/projects`,
`/consultant/projects`, `/me/language`), and invitations
(`/consultant/projects/{id}/invitations`, `/consultant/invitations/{id}/revoke`),
and conversations and messages (`/projects/{id}/conversations`, its
`{number}/messages` (read and post), and Burak's
`/consultant/projects/{id}/conversations` start and `active/finish`),
and the project image (`GET /projects/{id}/image` for members, Burak's
`POST /consultant/projects/{id}/image` and `.../image/remove`),
and the privacy notice's contact (`GET /privacy/contact`, open to anyone),
and Burak's deletions of a person's account or a whole project (`POST /consultant/people/{userId}/delete` and
`/consultant/projects/{projectId}/delete`, with the typed name; their statements are `deploy/delete-*.sql`, shared with `cleanup.sh`),
and the shared summary (`GET /projects/{id}/summary`, an owner's
`.../summary/{statementId}/reaction` and `.../reaction/remove`, and Burak's
`/consultant/projects/{id}/summary` add and its `{statementId}/confirm`, `edit` and
`remove`),
and the Lead's suggestions for the shared summary, all Burak's (`/consultant/projects/{id}/summary-proposals` to
ask and to read, and `.../{proposalId}/approve` and `reject`; allowed in every AI mode, never confirmed, and
owners never see them),
and the idea page's job flow and similar businesses, typed by Burak as versions (his `/consultant/projects/{id}/outputs/{kind}`, `job-flow` or `similar-businesses`, to read and save; members' `GET /projects/{id}/idea` returns the latest version of each),
and the private specialists' runs, all Burak's (`POST` and `GET /consultant/projects/{id}/agent-runs`: the Clarity Reviewer
or the Domain Specialist reads the active conversation, or the Lead itself asks one for a view before a chat draft (the project's `leadMayConsult` switch, Review mode only, once per draft, trigger `lead`; its marker `CONSULT <specialist>: <reason>` is never posted; `prompts/consult.md`), the reviewer with an optional `focus` (`find-gaps`, `check-agreement` or `review-pacing`), allowed in every AI mode, never shown to owners; `.../agent-runs/{runId}/to-queue` turns a suggested text into an ordinary draft for his queue; his queue and the AI activity screen show them),
and the Summary Editor's drafts of the snapshot and guide, all Burak's (`agent-runs` with role `summary_editor`, `output` and
for a guide `conversation`; `GET /consultant/projects/{id}/output-drafts` and `.../{draftId}/approve` and `reject`; allowed in
every AI mode, prompt `prompts/summary-editor.md`; owners read nothing of a draft until he approves it),
and in the same way the job flow (role `visual_mapper`, `output` `job-flow`, `prompts/visual-mapper.md`) and the similar
businesses comparison (role `domain_specialist`, `output` `similar-businesses`, optional `focus`,
`prompts/comparison.md`; a draft card never carries a link from the model),
and the idea snapshot and next-conversation guide (outputs `idea-snapshot` and `next-guide`; owners read the snapshot and
each conversation's topic, never the questions), a conversation's stage (Burak's `.../conversations/{number}/stage`) and the
members' print version of the idea and summary,
and the Lead's drafts in Review mode, all Burak's (`/consultant/projects/{id}/drafts`,
`.../conversations/{number}/lead` to ask for one (with an optional `command`: `clarify`, `real-example`, `pause-questions` or `correct`, whose instruction comes from `prompts/facilitator.md`), Burak's
`.../conversations/{number}/stay-high-level` (`{ "on": true|false }`, audited: while on, every Lead request in that conversation carries the instruction), and
`.../drafts/{draftId}/approve`, `reject` and `redraft`), and each conversation's AI mode
(Burak's `.../conversations/{number}/ai-mode`: `off`, `review` (the default) or `automatic`,
audited; owners' reads carry only `aiPaused`). A background worker writes the drafts
with the model from `Ai:*`. Approving one posts it as the AI assistant's message, which everyone in the discussion sees.
Requests eligible to post automatically omit private project instructions and guide questions.
An owner sends the statement's displayed `version` when reacting or removing a reaction.
A stale version returns 409 (`statement_changed`).
In `automatic` the worker posts a reply to a message itself unless the discussion moved on;
`off` writes nothing. `@Lead` in any member's message calls the Lead under the mode.
The Lead may offer 2 to 5 options with a question (kept on the draft, which Burak can edit);
an owner's answer is their own message sent with `answersOption`, never a decision.
A worker also emails members one project address when something waits for them (the
switch is `GET`/`PUT /me/notifications`, on by default; opening a project re-arms it).
The API also translates every message in the background, into each other language, with
the same `Ai:*` settings (`prompts/translate.md`, a separate model seam and worker); the
message read carries `translation` for the reader's language, and a read with a cursor
also carries `updated`, the messages already read that gained a translation since.
It translates owners' corrections on the shared summary the same way; the summary read
carries `translation` on each correction.
- Install: `npm --prefix src/web install`
- Run the demo: `npm --prefix src/web run dev` (http://localhost:5173)
- Run against the API: start the API (`dotnet run --project
  src/api/IdeaDiscovery.Api --launch-profile http`, port 5270), then
  `npm --prefix src/web run dev:api`; Vite forwards `/api` to it
  (`API_PROXY_TARGET` overrides the address). Sign in with a link from
  `src/api/IdeaDiscovery.Api/emails/`. The `.claude/launch.json`
  configurations `api-dev` and `web-api` do the same.
- Build and type-check: `npm --prefix src/web run build:demo` and
  `npm --prefix src/web run build:api` (a plain `build` needs
  `VITE_DATA_SOURCE` and fails without it)
- Web tests (Vitest): `npm --prefix src/web test`
- API build and tests (.NET 10 SDK): `dotnet test src/api`
- New database migration: `dotnet tool restore`, then
  `dotnet ef migrations add <Name> --project src/api/IdeaDiscovery.Api`
- Outside Development the API refuses to start without
  `ConnectionStrings:Default`, `Auth:TokenKey` (a secret of at least 32
  characters) and `App:PublicBaseUrl` (the https address links are built
  from). It also needs `Consultant:Email`, `Privacy:ControllerName` and
  `Privacy:ContactEmail` (who the privacy notice names, from settings only,
  never from the repository), `Email:Provider` (`Resend`, with
  `Email:From` and `Email:Resend:ApiKey`), `Proxy:KnownProxy` (the one
  proxy's IP address), `DataProtection:KeysPath` (a folder for the keys) and
  the Lead's three: `Ai:Provider` (`Anthropic`), `Ai:Model` (the model ID) and
  `Ai:Anthropic:ApiKey`. It lists every missing setting at once. Set them as environment
  variables or server settings, never committed. In Development `Ai:Provider` is
  `Fake` (no real AI call); with it unset there is no Lead and the API starts with a
  warning.
- Emails: in Development `Email:Provider` is `Folder`, so sign-in emails
  are saved as `.eml` files in `src/api/IdeaDiscovery.Api/emails/` (open one
  to sign in locally). `Folder` is refused outside Development, and so is
  no provider: the API refuses to start. (In Development with none set, it
  starts with a warning and sends nothing.)
- Check links in the docs: `powershell -File tools/check-doc-links.ps1`
- Check the Docker images (needs Docker, openssl and free ports 80 and 443): build
  both (`docker build --target api -t ghcr.io/burakata/idea-discovery-app/api:local .`,
  the same with `web`), then `IMAGE_TAG=local bash tools/check-docker-stack.sh`.
- CI (`.github/workflows/ci.yml`) runs all of these on every pull request.
