# Idea Discovery Rooms

A web app where a software consultant (Burak) and business owners clarify a
business idea together, helped by an AI assistant. Burak creates a project for
each idea and invites its owners, any number of them. Each project's room has
three sections: **The idea**, **Discussion** and **Shared summary**. The
discussion is one active conversation; Burak finishes it and starts the next,
and finished ones stay readable. Nobody needs to be online at the same moment.

The goal is to understand what the owners want and how they imagine the
business working. This is not the owners' business app: it collects business
requirements only, with no technical detail.

The owners are not technical, use phones and desktops, and prefer English or
Turkish. Burak is the only consultant in Phase 1. One public AI Lead drafts
questions, recaps and summary updates; private specialists answer only Burak or
the Lead.

## Where to look
- **Scope:** the Phase 1 PRD, `docs/prd/Idea_Discovery_Rooms_Phase_1_PRD.md`, and
  nothing else. Read it before planning.
- **What works today:** README.md; the demo, PROTOTYPE.md; outside services and
  hosting, docs/integrations.md; endpoints, the `*Endpoints.cs` files in `src/api`.
- **Before changing code:** docs/engineering.md.
- **Before changing a screen:** docs/design.md. Every screen is made for a phone
  (390px) and a desktop (1280px) alike, and the design-review skill runs before it
  is called finished.
- **Why something is the way it is:** search docs/decisions.md for your subject.
  Do not read it whole.

## Core rules
Breaking one of these does not break the build. Nothing fails; owners are
simply misled.

- **Burak approves first.** Each conversation has an AI mode: Off, Review (the
  default: nothing the AI writes reaches owners until Burak approves, edits or
  rejects it) or Automatic (chat replies go out selectively). Summary, job-flow
  and sketch changes always need approval.
- **Private stays private.** Owners never see drafts, specialist results, agent
  activity or Burak's private notes. The server enforces this, not the screens.
  A request that can post automatically never carries the project's private
  instructions or the guide's questions.
- **Nothing unconfirmed is shown as fact.** Every statement is Confirmed, an
  Early interpretation or an Open question, and is labelled as such.
- **Owners react, Burak confirms.** Owners mark a statement "Right" or "Not
  right". Only Burak moves it to Confirmed.
- The AI helps clarify the idea. It never decides what the business should be,
  and never asks owners about technology, platforms or features.
- Build Phase 1 only, as listed in the PRD. Anything else goes to the PRD's
  future feature register, not into code.

## Language
- English is the source; Turkish is added in the same change. Every owner-facing
  string and all project content exist in both.
- The EN | TR switch is per person and remembered. It changes the app's text and
  the language the AI uses with that person.
- Messages are stored as written and never replaced. When one is not in the
  reader's language, a translation is shown beneath the original.
- British spelling. Code, comments, commits and docs are in English.

## Content and prompts
- What a project says (name, intro, job flow, similar businesses, participants, AI
  instructions) is project data in both languages. It never sits inside a
  component, and nothing from one project becomes a default for another.
- AI prompts live in `prompts/`, written from the AI Discovery Playbook in
  `docs/playbook/`. They are loaded from there at runtime, never copied into code.
- In the demo, project data comes from config files, and
  `prompts/idea-context.*.md` must say the same. Update them together.
- `docs/reference/` is the earlier prototype. Use its look, not its code.

## Security
- Only the API calls Claude. The key stays on the server: never in the browser,
  never committed. Model, AI provider and email service come from configuration.
- Invitations and links copied by Burak are single-use and expire. A requested
  email's link and its six-digit code are one credential: using either spends
  both. A bookmarked address never grants access; the server checks membership.
- This repository is public. Keep customers, family and Burak's day job out of
  files, commits and pull requests.

## Working here
- Every change goes through the dev-loop skill. The main session leads and does
  not write app code: the implementer does, and a reviewer reads it with fresh
  eyes.
- Work in small steps, one pull request each. Burak approves the plan; after that,
  carry on to its next step without asking. Merging goes by risk (dev-loop,
  "Merging").
- When a requirement is unclear, ask instead of assuming: one decision at a time,
  with a recommendation.
- Record every product or technical decision in docs/decisions.md.

## Commands
`src/web` is one React client, built for one of two data sources: `demo` (sample
data, simulated sign-in and AI, published on GitHub Pages) or `api`. The demo is
never part of an `api` build. `src/api` is ASP.NET Core on .NET 10 with SQLite.
CI runs the checks below on every pull request.

- Install: `npm --prefix src/web install`
- Demo: `npm --prefix src/web run dev` (http://localhost:5173)
- Real client: `dotnet run --project src/api/IdeaDiscovery.Api --launch-profile http`
  (port 5270), then `npm --prefix src/web run dev:api`. Emails, with their sign-in
  links, are saved in `src/api/IdeaDiscovery.Api/emails/`, and the AI is a fake.
- Web build and type-check: `npm --prefix src/web run build:demo` and
  `npm --prefix src/web run build:api` (a plain `build` fails on purpose)
- Web tests: `npm --prefix src/web test`
- API build and tests: `dotnet test src/api`
- New migration (applied on startup): `dotnet tool restore`, then
  `dotnet ef migrations add <Name> --project src/api/IdeaDiscovery.Api`
- Links in the docs: `powershell -File tools/check-doc-links.ps1`
- Docker images (needs Docker, openssl and free ports 80 and 443): build both
  (`docker build --target api -t ghcr.io/burakata/idea-discovery-app/api:local .`,
  the same with `web`), then `IMAGE_TAG=local bash tools/check-docker-stack.sh`
- Settings a real server needs: `deploy/.env.example`. Outside Development the API
  refuses to start without them and names every missing one.
