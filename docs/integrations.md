# Integrations

Every outside service and main building block the app depends on: what it
does, why we need it, what data it sees and whether it is in use yet. The
decisions behind each are in [decisions.md](decisions.md).

When one is added, changed or removed, update this file in the same pull
request.

## At a glance

| Name | What it is for | Sees owners' data? | Status |
|---|---|---|---|
| [Hetzner](#hetzner) | The server the real app runs on (Helsinki, Finland) | Yes, stores the database and images | In use since 2026-12-02 |
| [Docker](#docker) | Packs the app so it runs the same everywhere | No (runs on our server) | In use since 2026-12-02 |
| [Caddy](#caddy) | The front door: HTTPS and what visitors can reach | Passes it through | In use since 2026-12-02 |
| [Let's Encrypt](#lets-encrypt) | Free HTTPS certificates, fetched by Caddy | No, only the address | In use since 2026-12-02 |
| [Resend](#resend) | Sends the sign-in, invitation and “something is waiting” emails | Names, email addresses, links and sign-in codes. Stored by Resend in the US | In use since 2026-12-02 |
| [SkiaSharp](#skiasharp) | Cleans and resizes uploaded project images | No (runs on our server) | In use, M1 PR 8c |
| [Claude API](#claude-api) | The AI assistant | Yes: conversation content | Planned, M2a |
| [GitHub](#github) | Code, checks on every change, the public demo, the app's published images | No (demo data only; the images hold no data) | In use |
| [DNS host](#dns-host) | Holds the domain's address and email records | No | In use since 2026-12-02 |

"Runs on our server" means the code is part of the app itself: nothing
leaves the server because of it.

## How they fit together

A visitor's browser reaches **Caddy** over HTTPS (certificate from
**Let's Encrypt**). Caddy passes the request to the app, which runs in a
**Docker** box on a **Hetzner** server in Finland. The images come from GitHub's registry. When Burak uploads a
picture, **SkiaSharp** cleans it before it is stored. When someone needs a
sign-in link, the app asks **Resend** to email it. From M2a, the app sends
conversation text to the **Claude API** and gets the AI's drafts back.

## Hetzner

**The computer the app runs on.** The app has to live on a machine that is
always on and reachable from the internet. Hetzner rents small servers by the
month for a few euros. Ours is in its Helsinki data centre in Finland, so what
the app stores itself (the database and images) stays in the EU. Email is different:
see Resend, which keeps email content and delivery data outside the server.

- **Data:** everything the app stores: the SQLite database (people,
  projects, messages, sign-in records) and uploaded images, on the server's
  own disk.
- **Privacy notice:** yes, as where the data is stored.
- **Server:** CPX12 (1 AMD vCPU, 2 GB memory, 40 GB disk), Ubuntu 26.04 LTS,
  in Helsinki; €9.49 a month plus €0.50 for the IPv4 address, before VAT
  (December 2026).
- **Backups (when switched on):** Hetzner's daily server backups, seven kept,
  stored in the same location (Helsinki) and deleted with the server. They copy
  a running server, so the app writes its own consistent database copy every
  hour (`backups/latest-consistent.db`) for them to contain. See
  [deployment.md](deployment.md#backups-and-restore). Burak switches them on in
  the Console; the release gate needs them on and one restore tested.
- **Data-processing agreement:** concluded by Burak, as the account owner, at
  <https://accounts.hetzner.com/account/dpa>.
- **Decided:** 2026-11-20 (hosting rows in decisions.md); Helsinki chosen
  2026-12-02.

## Docker

**A sealed box for the app.** The app needs a particular .NET version, the
image library and some settings. Docker packs all of that into one image that
runs the same on a laptop, in CI and on the server. Without it the server is
set up by hand and slowly drifts from what was tested. Updating means
swapping in the new box; rolling back means going back to the old one.

- **Data:** none of its own. The database and images live in a folder on the
  server's disk that the box uses, so they survive updates.
- **Decided:** 2026-11-20 (hosting row).

## Caddy

**The front door, which gives us HTTPS.** Browsers need HTTPS (the padlock)
before sign-in cookies can be sent safely. Caddy sits in front of the app,
gets and renews free certificates automatically, and decides what visitors
can reach: the pages, and the API only under `/api`. Without it someone would
renew certificates by hand, and the API would face the internet directly.

- **Data:** every request passes through it on our own server; it stores
  nothing about owners.
- **Decided:** 2026-11-27 (M1 PR 9b): the official `caddy:2` image, with the
  client's files and the Caddyfile baked in. Setup: [deployment.md](deployment.md).

## Let's Encrypt

**Free HTTPS certificates.** Caddy asks Let's Encrypt for the certificate for
the app's address and renews it before it runs out.

- **Data:** only the app's address (the subdomain). No owner data.
- **Status:** comes with Caddy.

## Resend

**The service that sends the app's emails.** The app asks Resend to deliver a
one-time link to the invited person. Returning members can request a single
email containing both a link and a six-digit code. Notifications use an ordinary
project address. Resend's free plan allows 100 emails a day, and these
notification emails count towards that. The app creates, expires and checks
both the link and the code. Resend
processes and stores email information outside the Hetzner server, and some
of that may be in the US, so it must be included in the privacy notice. Not
everything about the owners stays in Europe because of this.

- **Data:** the recipient's name and email address, and the email's text,
  including the sign-in link and, on requested sign-in emails, the code.
- **Sends from:** `rooms.<Burak's domain>`, checked by SPF and DKIM records.
  The domain is set on the server only, never in the code.
- **Free plan:** 100 emails a day, 3,000 a month, 3 domains, data kept for 30
  days (resend.com/pricing, checked 2026-12-02).
- **Where the data is:** our domain sends from the Ireland region
  (eu-west-1), but the region only decides where emails are sent from. Resend's
  regions page says all account data, including email metadata, logs and API
  records, is stored in the US whatever the region. Its data-processing terms
  (§6.1) say its main processing is in the US, with transfers covered by the
  EU standard contractual clauses and the EU-US Data Privacy Framework. Its
  subprocessors (list dated 2026-11-05) are all US companies, among them AWS,
  Supabase, PlanetScale, Vercel and Google. The pages do not say how long the
  email text itself is kept after sending. Checked 2026-12-02.
- **Privacy notice:** yes, with the above.
- **Replaceable:** the app sends through an adapter, so another email
  service can be configured later.
- **Decided:** 2026-11-20 (email rows).

## DNS host

**Where the domain's records live.** Burak's domain is registered with
GoDaddy, whose DNS holds the app's address record and the email records
Resend needs (DKIM, the sending records, DMARC). The domain itself is never
written in the repository.

- **Data:** none of the owners'; only the records above.
- **In use:** since 2026-12-02.

## SkiaSharp

**Cleans uploaded images.** An uploaded file can hide things: a phone
photo's location, or content made to attack a browser. SkiaSharp redraws every
upload as a fresh WebP image, which reduces risk and strips the metadata we
test for (it does not make every file safe), and it shrinks very large
photos. It is a code library (MIT licence, .NET
Foundation), not an outside service.

- **Data:** the uploaded image, on our own server only.
- **For deployment:** it needs its Linux library inside the Docker image, and
  redrawing a very large photo briefly uses about 160 MB of memory, so the
  server needs enough memory.
- **Decided:** 2026-11-26.

## Claude API

**The AI assistant.** From M2a the Lead (and from M3 the private specialists)
are written by Claude. Only the server calls it; the key never reaches a browser.

- **Data:** the conversation text and project content the AI needs for each
  task, kept to the minimum (PRD §10). In M2a that is the messages of the current
  conversation with the names of the people who wrote them (never email
  addresses), the project's title and introduction and the consultant's
  instructions for the assistant on that project, sent to suggest questions;
  translating sends only the one text: a message or an owner's correction.
  When the consultant asks for suggestions to the shared summary, or for the
  assistant to review the conversation (the Clarity Reviewer), the shared summary
  goes too, with the owners' reactions, corrections and names. When he asks for
  background on a topic (the Domain Specialist), the conversation and the topic
  he types go. If he has allowed it for a project, the Lead itself may ask one of these specialists for a view before it drafts a reply (Review mode only, once per draft); the same conversation goes, and the answer stays private to him. When he asks for a draft of the idea snapshot or the
  next-conversation guide (the Summary Editor), the shared summary, the approved
  outputs, the project's background and instructions and the discussion go. The
  same goes for a draft of the job flow (the Visual Mapper) or of the similar
  businesses comparison (the Domain Specialist), with the focus he types.
- **Privacy notice:** yes, and it already says the following (checked
  2026-12-02; status stays planned until the Lead is switched on in M2a).
  The contracting party is Anthropic Ireland. Data may be processed outside the
  EU, including in the US, under the EU standard contractual clauses. Anthropic
  deletes the data sent to it within 30 days, except content flagged by its
  safety systems, which it may keep for up to 2 years. It does not use
  the data to train its models. Sources: privacy.claude.com articles
  [7996866](https://privacy.claude.com/en/articles/7996866) and
  [7996868](https://privacy.claude.com/en/articles/7996868),
  [anthropic.com/legal/commercial-terms](https://www.anthropic.com/legal/commercial-terms)
  and [anthropic.com/legal/data-processing-addendum](https://www.anthropic.com/legal/data-processing-addendum).
  Recheck them when the Lead is switched on and whenever the notice changes.
- **Replaceable:** called through a provider adapter; the model is set in
  configuration.
- **Decided:** 2026-11-20 (AI provider row).

## GitHub

**Where the code lives and is checked.** The repository, the pull requests,
the CI checks that run on every change, and GitHub Pages, which hosts the
public demo.

- **Data:** none of the owners'. The demo uses invented sample data and keeps
  everything in the visitor's own browser.
- **Container registry (GHCR):** CI builds the app's two Docker images (the
  API, and Caddy with the client) and publishes them, tagged with the commit,
  to GitHub's container registry when a change is merged to `main`. The
  images are public and hold no settings or data; the server runs one commit's
  tag, never `latest`. Decided 2026-11-27 (M1 PR 9b).
