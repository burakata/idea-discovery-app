# Idea Discovery Rooms

A web app where a software consultant and business owners clarify a business
idea together, helped by an AI assistant. Each project has a room with three
sections: **The idea**, **Discussion** and **Shared summary**. Nobody needs to
be online at the same time.

The app collects business requirements: what the business is, who it serves,
how a job runs and how money is made. It is not the owners' business app, and
it does not judge whether the idea will work. Owners can use it in English or
Turkish.

**Status:** Phase 1 in progress. M0, M1 and M2a are done: the app is
deployed, and M2a's release gate was passed on 7 December 2026, so real
business owners may join. M2b's code is merged; its check on the deployed app
comes next. The shared summary's first part, without AI, is built ahead of M3,
and the Lead's suggestions for it are built, with their screens. See the
[milestones](https://github.com/burakata/idea-discovery-app/milestones).

What works against the real API:
- **Sign-in and projects:** the consultant invites people by personal link,
  and people can ask to join. Returning members who request an email can use
  its link or enter a six-digit code, with their email address, in any
  browser. Either works once. Owners with one project go straight into it. A bookmark
  or notification opens the requested room after sign-in and a membership check.
- **The room:** the idea page (with an optional project image), the shared
  discussion and the shared summary. The idea page gives each owner one
  next step based on their unsent reply, the discussion and their feedback
  on the current summary. Before inviting people, open the first discussion
  to write a question or request a private AI draft and review it.
- **The Lead:** in Review mode it writes drafts that only Burak sees, and
  nothing reaches owners until he approves it in his queue. Each discussion
  has an AI mode that only Burak changes: Off (the AI stays silent), Review
  (the default) or Automatic (the Lead's chat replies go out without
  approval, and it may choose not to reply). Anyone in the discussion can call
  it by writing `@Lead`. Owners can also turn on **Mention AI**, type a
  question and press **Send question**. Everyone in the discussion sees it.
- **Short multiple-choice questions:** the Lead may offer a few options with a
  question (Burak can edit or remove them before approving). The app adds
  "Something else" and "Not decided"; an owner's answer is their own message,
  never a decision. The browser keeps a selected answer and its optional
  note together on this device until sent, cleared or signed out.
- **Instructions for the AI:** Burak writes background and guidance for the
  assistant on each project, in English and Turkish. Reviewed drafts and
  summary suggestions use this guidance. The server leaves it and the guide's
  private questions out of requests that can post automatically.
- **The idea page's content:** Burak types the job flow and the similar
  businesses in both languages, kept as versions; owners see the latest, and
  "still unclear" lists the summary's open questions.
- **The shared summary:** owners answer Right or Not right (with a
  correction) for the wording they read. If Burak edits it in the meantime,
  they see the updated statement before answering again.
  Burak adds, confirms, edits and removes statements.
  In the API build, owners see newly shared points and idea snapshots
  without reloading. The idea and summary pages check every 30 seconds
  while visible and on return. An open correction pauses summary checks.
- **The Lead's summary suggestions:** Burak asks (in any AI mode) and reads
  each suggestion in both languages, with the discussion messages it rests on
  and, for a reworded statement, the words now and the suggested ones. He
  approves it (with or without his own edit) or rejects it; owners see nothing
  until it is approved, and it is never Confirmed. Under each statement he can
  open "From the discussion".
- **The specialists:** Burak asks the Clarity Reviewer or the Domain Specialist
  from his queue page, reads the answer with the messages it cites, and can
  send a suggested question to his queue as an ordinary draft. Every run is
  listed on his "AI activity" screen; owners never see any of it. With the
  project's switch "The assistant may consult the specialists privately" on,
  the Lead may also ask one specialist itself before it drafts (Review mode
  only); the queue says so and the run shows in the activity as asked by the
  assistant.
- **The facilitator controls:** Burak's "Ask the AI assistant" menu in the
  discussion holds the Playbook's ten controls. Clarify, Real example, Pause
  questions and Correct ask the Lead for a draft that follows that
  instruction; Find gaps, Check agreement and Review pacing run the Clarity
  Reviewer with that focus; Summarise asks for summary suggestions; Call
  specialist opens the Domain Specialist; and Stay high-level is a switch that
  keeps every Lead request in the conversation to the basic idea. Nothing
  reaches owners until he approves it. The instructions are in
  `prompts/facilitator.md`.
- **Translations:** a message, or a summary correction, not in the reader's
  language shows a translation beneath it, made in the background and stored;
  the original is never changed.
- **Privacy and backups:** a privacy notice in English and Turkish, linked
  from every page a visitor sees; personal details in sign-in records are
  removed after 30 days; an hourly consistent copy of the database for the
  server's backups; and a tested script that re-applies removals after a
  restore, before the app starts.

## How it works

- **The consultant approves what the AI sends.** By default nothing the AI
  writes reaches owners until the consultant approves, edits or rejects it.
- **Nothing unconfirmed is shown as fact.** Every statement is Confirmed, an
  Early interpretation or an Open question, and is labelled as such.
- **Owners react, the consultant confirms.** Owners mark a statement "Right"
  or "Not right"; only the consultant moves it to Confirmed.

The full scope is in the [Phase 1 PRD](docs/prd/Idea_Discovery_Rooms_Phase_1_PRD.md),
and every decision in [docs/decisions.md](docs/decisions.md).

## System design

Owners and the consultant use one web app. Only the server talks to the AI
and the email service; the API key never leaves it.

```mermaid
flowchart TB
    owners["Business owners<br/>phone or desktop, EN or TR"] --> web
    consultant["Consultant<br/>approves AI, confirms"] --> web
    web["React web app<br/>runs in the browser"] -->|HTTPS| caddy
    subgraph server["Hetzner server, Helsinki (Docker, daily backups)"]
        caddy["Caddy<br/>HTTPS, web files"] --> api["API<br/>ASP.NET Core, .NET 10"]
        api --> db[("SQLite<br/>database")]
        api --> workers["Background workers<br/>AI drafts, translations, email"]
        workers --> db
    end
    workers --> claude["Claude API<br/>drafts, translations"]
    workers --> resend["Resend<br/>sign-in and notification emails"]
    github["GitHub<br/>code, CI, images"] -->|update.sh| caddy
```

What happens when an owner writes, in Review mode (the default):

```mermaid
flowchart LR
    a["Owner writes<br/>a message"] --> b["Saved first,<br/>never lost"]
    b --> c["Lead worker<br/>asks Claude"]
    c --> d["Draft waits in<br/>the consultant's queue"]
    d --> e["Consultant edits<br/>and approves"]
    e --> f["Posted, then<br/>translated"]
```

In Automatic mode the Lead's chat replies skip the queue; in Off it stays
silent. Changes to the shared summary always wait for the consultant. The demo build runs the same
React app with sample data and simulated AI, and never reaches the server.

## The prototype

**[Try the demo](https://burakata.github.io/idea-discovery-app/)** in your
browser. The AI and sharing are simulated, and each visitor's demo lives only
in their own browser: nothing is sent anywhere, and **Reset demo** starts
again.

The idea page in the clickable prototype, on desktop and on a phone. The
"Home-cooked meals" project is invented sample data.

<img src="docs/design-review/screenshots/idea-1280-en.png" alt="The prototype's idea page at desktop width" width="640">
<img src="docs/design-review/screenshots/idea-390-en.png" alt="The prototype's idea page at phone width" width="195">

## Roadmap

- [M1 · Real collaborative foundation](https://github.com/burakata/idea-discovery-app/milestone/2): sign-in, projects and a shared discussion, without AI.
- [M2a · Lead pilot](https://github.com/burakata/idea-discovery-app/milestone/6): the AI Lead in Review mode with Burak's approval queue, translations beneath messages, and the privacy notice, retention and tested backups, so a first customer's owners can take part.
- [M2b · Rest of Lead AI, approvals and control](https://github.com/burakata/idea-discovery-app/milestone/3): AI modes per conversation (Off, Review, Automatic) and `@Lead` mentions.
- [M3 · Understanding, specialist oversight and outputs](https://github.com/burakata/idea-discovery-app/milestone/4): reactions and confirmation, private specialists, summaries and diagrams.
- [M4 · Pilot hardening](https://github.com/burakata/idea-discovery-app/milestone/5): polish, deletion in the app, notification emails and the full pilot with real owners.

## Running it

**The web prototype** (demo data in your browser) needs Node.js 20.19 or
later, or 22.12 or later:

```
npm --prefix src/web install
npm --prefix src/web run dev
```

Open http://localhost:5173 and press **Try the demo**. Once in, **View
as**, in the strip at the top, switches between the owners and the
consultant; **Reset demo** starts again. [PROTOTYPE.md](PROTOTYPE.md) lists
what is simulated.

**The API** needs the .NET 10 SDK. It has email links and codes, projects and
their images (re-encoded on the server with SkiaSharp), invitations, asking
to join, conversations, the Lead's drafts and AI modes, translations and the
shared summary:

```
dotnet test src/api
dotnet run --project src/api/IdeaDiscovery.Api --launch-profile http
npm --prefix src/web run dev:api
```

The last two run the real client against a local API. Use the link or code
from the emails saved in `src/api/IdeaDiscovery.Api/emails/`. The room's
idea page, shared summary, discussion and Burak's queue of the Lead's drafts use
the API; only Burak's private notes are demo-only for now. The shared
summary has statements in three groups, owners' Right and Not right (with a
correction), and Burak's add, confirm, edit and remove, with their source and
who said them; owners' corrections are translated beneath them. Burak's queue also
holds the Lead's summary suggestions. In
Development the API answers with a fake model, so no real AI call is made.
People get one email when something starts waiting for them in a project
(owners: Burak's or the assistant's message, an early interpretation to react
to; Burak: a draft, a suggestion or a join request) and can turn it off with
the switch in the app.

## Deploying it

The app runs on one small server behind Caddy, from two Docker images that CI
builds. [docs/deployment.md](docs/deployment.md) is the step-by-step guide
(server, DNS, email, first start, updates and rollback, backups and a tested
restore, and how to handle a privacy request by hand). Updates run with one
command from Burak's computer, `tools/deploy.ps1`. It was first deployed
on 2 December 2026; M2a's release gate was passed on 7 December 2026.

## What is where

| Path | Contents |
|---|---|
| `src/web/` | The client: React, Vite and TypeScript, built as the demo or against the API |
| `src/api/` | The API: ASP.NET Core on .NET 10, with its tests |
| `deploy/` | What the server runs: the compose file, the Caddyfile, `.env.example`, the update and rollback scripts, and `cleanup.sh` with the `delete-*.sql` files for deletions on the server and after a restore (Burak deletes people and projects in the app) |
| `prompts/` | The AI assistant's prompts, read from these files |
| `docs/prd/` | The Phase 1 PRD, the single source of scope, with its milestones (§11) and future feature register (§12) |
| `docs/playbook/` | The AI Discovery Playbook v1.1, which the Lead's prompts are written from |
| `docs/archive/` | Superseded documents: the v1 brief, the v0.1 PRD PDF, and decisions that were replaced or are finished |
| `docs/design.md` | Look and layout rules, for phone and desktop |
| `docs/decisions.md` | Product and technical decisions in force, and open questions |
| `docs/engineering.md` | Principles for writing and reviewing code |
| `docs/deployment.md` | Burak's step-by-step guide to deploying the app on the server |
| `docs/integrations.md` | Every outside service and main building block: what it is for, what data it sees, its status |
| `docs/design-review/` | Design and owner-test reports, with screenshots |
| `docs/reference/` | The earlier prototype and the printed feedback document, for reference only |
| `tools/` | The deploy script (`deploy.ps1`), the docs link check, the CI checks for the built client and the Docker images, and `tools/screenshots/` for review screenshots |
| `.claude/` | The Claude Code setup: the dev loop, subagents, skills and blocked commands |

## How work is done

- **One loop for every change.** Every change goes through the dev loop in
  `.claude/skills/dev-loop/SKILL.md`: plan, implement, review, verify,
  report.
- **Claude Code does the work, in three roles:**
  - a lead session plans, reviews and reports;
  - an implementer subagent writes the code;
  - a code-reviewer subagent reviews it, with a security-reviewer subagent
    for the API, sign-in, AI calls and configuration.
- **A branch and pull request for each task.** A merge into
  `main` needs green CI checks and the project owner's yes, given for the
  change or with its plan. Only documentation and added tests go in without
  asking.
- **Milestones and acceptance tests on GitHub.** The PRD's milestones (M0, M1, M2a,
  M2b, M3, M4) are GitHub milestones, and its acceptance tests A01 to A16 are issues
  labelled `acceptance-test`, each in the milestone whose exit criteria name
  it.

The real build is an ASP.NET Core API on .NET 10 with SQLite and a React
client, hosted on Hetzner in Helsinki, Finland, with email through Resend and the
Claude API called from the server only. See
[docs/integrations.md](docs/integrations.md) for what each service is for,
and [docs/decisions.md](docs/decisions.md).
