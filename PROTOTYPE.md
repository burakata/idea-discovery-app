# Prototype: Idea Discovery Rooms

The demo build of the client: a clickable version that shows how the app
looks and feels. It has no backend, no database, no real sign-in and no AI.
Nothing leaves the browser. The same client also builds against the real
API (`npm --prefix src/web run dev:api`, see CLAUDE.md); this file is about
the demo.

## Run it

Try it online at https://burakata.github.io/idea-discovery-app/ (deployed
from `main` by `.github/workflows/pages.yml`), or run it locally:

```
npm --prefix src/web install
npm --prefix src/web run dev
```

Open http://localhost:5173. It opens on the signed-out home page, as the
real app does; press **Try the demo** to go in as Burak. The sample
project, "Home-cooked meals" / "Ev yemekleri", is **invented**: its owners,
messages and reactions are sample data, not a real idea.

To preview the online build locally under the same sub-path, build it from
PowerShell (Git Bash rewrites the path), then start the `pages-preview`
configuration in `.claude/launch.json`:

```
npm --prefix src/web run build:demo -- --base=/idea-discovery-app/
```

## How to use it

- **The amber strip at the top** is the prototype's own controls. It is not
  part of the app.
  - **View as** switches between the three owners and Burak once you are
    signed in. The real app is asynchronous, so this is how you see every
    side from one browser.
  - **Reset demo** puts everything back to the start, signed out.
- **EN | TR** is the real language switch. It is per person: switch View as
  and you get that person's language.
- To see the personalised home, open **The idea** as an owner. Choose a
  reply in **Discussion**, leave it unsent and return to **The idea**.
  Follow the main action back to your reply. Switch owners to see that
  each person has their own next step.
- For a first interview, create a fresh project as Burak and open its empty
  **Discussion**. Choose **Draft first question** and review the scripted
  draft before approving it. You can also write your own first question.
  An owner who arrives before anyone posts sees a writing prompt.
- Things to try:
  1. Press **Try the demo**, then open "Home-cooked meals" from the project
     list.
  2. Switch View as to Tom, open the Discussion, tap an option under the
     first customers question and add a note in the message box. Reload the
     page. The option and note should both be there. Press **Send answer**.
     Tom's name appears beneath the question. A
     later scripted draft ("How would the business make money?") comes with
     options that Burak can edit or remove in his queue before approving.
  3. Switch View as to Hasan, switch to TR, open the Discussion ("Sohbet")
     and send a message. You see "Gönderildi. Daha sonra burada bir yanıt görünebilir; beklemenize
     gerek yok." and no reply.
  4. Switch back to Burak and choose "Review drafts" to open "Waiting for you". The queue starts with a
     sample draft reply to Tom; like the real assistant, it keeps one draft
     waiting per conversation, so Hasan's message gets its own draft only once
     that one is approved or rejected. Approve it and it appears in the
     Discussion. The queue also starts with seeded items: a suggested summary change where two owners disagree
     (with the message it rests on; "Suggest summary changes" simulates a run and finds one more),
     and a job-flow change that records one owner's view while the step stays
     a question.
     Below the summary suggestions, the "Specialists" card has "Ask the Clarity Reviewer" and "Ask the Domain Specialist" (with a topic): each shows a simulated answer after a moment, and "Send to my queue" turns its suggested question into a draft. Under "Manage", "AI activity" lists every run. Expand "Run details" to see what the assistant read. On a phone, open "Manage" above the discussion. On the project form, the switch "The assistant may consult the specialists privately" makes later drafts in Review mode come with a simulated consult ("The assistant consulted the Clarity Reviewer", with what it said on request).
     On the "Idea page" screen, "Draft with AI" under the idea snapshot or the next conversation shows a simulated Summary Editor draft, labelled as scripted, with what it rests on; edit both languages, then approve or reject it. A waiting draft is also counted in the queue, with a "Review" link. The job flow (Visual Mapper) and the similar businesses (Domain Specialist, with an optional focus, marked "General knowledge, not checked") have the same button.
     In the discussion, the "Ask the AI assistant" menu (Burak only) holds the facilitator controls: "Draft a reply", Clarify, Real example, Pause questions and Correct (a scripted draft in the queue, labelled with the command), Find gaps, Check agreement and Review pacing (a simulated reviewer run with that focus), Summarise, Call specialist (opens the topic field on the queue page) and a "Stay high-level" switch. All of it is simulated. The demo's Pause questions is a scripted draft; the real build may end in no reply.
  5. In the Discussion, set the AI mode to **Automatic** (Burak's
     participants panel on desktop, **More** › **AI mode** on phones), switch
     to an owner and send another message. The reply arrives by itself after
     a moment. Writing `@Lead` calls the assistant in any mode but Off; owners
     can turn on **Mention AI**, type a question and press **Send question**
     to do the same. The question goes to the shared discussion. Selecting an
     answer turns the mention off, even if you then clear the selection. Set the
     mode to **Off** and the owners see a line that the assistant is not
     replying for now; nothing is drafted.
     In the Discussion, Burak's **More** menu has **Ask the AI assistant**
     and **Finish conversation** (it
     becomes read-only for everyone) and then **Start conversation 2**; the
     picker above the thread opens earlier conversations.
  6. As Tom, open the Shared summary and tap "Not right" on a statement.
  7. As Burak, confirm, edit, remove or add statements, then Export.
  8. As Burak, the project list also shows the empty example project.
  9. As Burak, press **Create project**, fill in the title and introduction
     in English and Turkish (and, if you like, the optional instructions for the AI assistant), then open **People** on the project you just
     created (or the example project). Expand **Invite someone** and invite a new
     address (the invitation appears; nothing is sent) and an existing one
     such as `tom@example.test` (the demo people's addresses are
     `<name>@example.test`, so Tom is added at once), copy a link (a labelled
     sample), look at someone's sign-ins and end one, remove a member, and **Delete account** (type the name to confirm).
  10. As Burak, on **People**, expand **Asking to join** and press
     **Turn on and copy link**. Open that link (or `/join/demo-home-meals`), and ask to join
     as a new person. Switch **View as** back to Burak, approve the request
     on People, then open the link again and press **Continue**: you are in
     as the new person.
  11. As Burak, open **Edit project** under **Manage**, then choose a PNG, JPEG
      or WebP image under "Project image" (up to 1 MB in the demo; the real
      app takes 5 MB). Open the project's idea page, or View as an owner who
      is a member: the image replaces the illustration. Remove it from the
      Edit project screen. The image stays in this browser. **Delete project** is at the bottom of the same screen (type the title to confirm).
  12. As Burak, open **Idea page** (on the project list, or in the room's links)
      and change the job flow or the similar businesses in English and Turkish:
      add, move or remove a step or a card, mark a step "Not known yet", then
      **Save**. Each save is a new version ("Version 2 · saved ..."); saving
      the same content again makes none. Open the project's idea page, or View
      as an owner, to see it. "Still unclear" there lists the shared summary's
      open questions.
  12. As Burak, on **Idea page**, edit the **Idea snapshot** and **Next
      conversation**, set the stage at the top of the Discussion, then View as
      an owner: the snapshot, the topic (never the questions) and the stage
      show, and **Print version** on the idea page puts the idea and the
      shared summary on one page.

| Person | Role | Starts as |
|---|---|---|
| Elif Yıldız | Business owner | Turkish |
| Hasan Aksoy | Business owner | Turkish; has not written anything yet |
| Tom Bennett | Business owner | English only |
| Burak | Software consultant | English; the demo starts as him |

## What is real

- The look: design tokens in `src/web/src/styles/tokens.css` and the shared
  components in `src/web/src/components/`.
- The project config in `src/web/src/projects/homeMeals.ts`, in English and
  Turkish, with its seeded demo data in `src/web/src/demo/seed.ts`. A second
  project is one more config file. The earlier pallet project is real client
  work and is kept only as reference in `docs/reference/`.
- The owner-facing strings in `src/web/src/strings/en.ts` and `tr.ts`. The
  build fails if a key is missing from either.
- The approval rules: AI messages wait for Burak unless the room's switch is
  on; summary and job-flow changes always wait; approved statements become
  early interpretations, never confirmed.
- When Burak edits a statement owners have already reacted to, their
  reactions stay, and each shows that it was given to the earlier wording,
  with those words. Burak types every statement in both languages; the demo
  never translates one.

## What is simulated

| In the prototype | In the real build |
|---|---|
| The assistant steps through the example questions in `prompts/interviewer.md`, whatever anyone writes. They are read from that file when the app is built | The Claude API, called from the server, with `prompts/interviewer.md` as the system prompt. The prompt must never reach the browser |
| After the last scripted line the assistant produces nothing more | A real discussion has no fixed end |
| The assistant answers every owner message and never stays quiet | `NO_PUBLIC_REPLY` when a message is between people |
| The summary suggestions are hand-written and seeded: "Suggest summary changes" only pretends to read the discussion and finds the next scripted one. The job-flow change is hand-written and seeded too | Written by the Lead from `prompts/summary.md` when Burak asks, for statements only (the job flow comes later); it writes both languages of a suggestion for Burak to check and approve |
| The specialists are simulated: asking only pretends to read the discussion and shows a generic sample answer built from the real message numbers (one review is seeded). "Send to my queue" makes a real demo draft, and the AI activity screen lists the simulated runs | The Clarity Reviewer and the Domain Specialist, called from the server with `prompts/clarity-reviewer.md` and `prompts/domain-specialist.md`; Burak alone sees their answers and the log |
| The Summary Editor's draft of the snapshot or next-conversation guide is a generic sample that cites real message numbers; nobody reads the discussion | Written from the server with `prompts/summary-editor.md`; Burak edits and approves it before owners see anything |
| The job flow and comparison drafts are one generic sample step and card | Written from the server with `prompts/visual-mapper.md` and `prompts/comparison.md`; Burak edits and approves them |
| The private note is one hand-written sample | Written by the AI from `prompts/consultant-notes.md` when Burak asks |
| Translations of the seeded messages are hand-written. Anything typed in the demo shows no translation line (decided 2026-11-26: nothing until a real translation exists) | Translations from `prompts/translate.md` for every message and owners' corrections. Summary statements are not machine-translated: Burak types each one in English and Turkish |
| The language of a typed message is taken to be the writer's language setting | Detect the language actually written |
| The seeded discussion, reactions and proposals are **invented**. No owner said any of it. Nothing starts as confirmed | Real messages and reactions from the real owners |
| Asking to join keeps the request in this browser's storage; nothing is sent, and the link is a labelled sample | A random project link Burak switches on; the request is tied to the asking browser by a private cookie, and Burak approves it in the app |
| The privacy notice names a sample contact (the demo's consultant persona and an `example.test` address) and says so; the text is the real notice's | The person responsible and the contact address come from the server's settings (`Privacy:ControllerName`, `Privacy:ContactEmail`) through `GET /privacy/contact` |
| "View as" decides who you are | Each person signs in on their own device using a personal link, a code from their requested email or an approved request to join |
| `?as=burak&lang=tr` in the address sets the viewer and language | Must not exist. It would expose Burak's queue to anyone |
| Everything is saved in this browser's local storage | A server and database shared by everyone in the room |
| Rooms come from config files in the code. The job flow and similar businesses are only seeded from config (version 1); Burak edits them in the app | The consultant creates projects in the app (PRD R01) |
| The idea snapshot and a next-conversation guide are seeded from the sample; Burak edits them and sets each conversation's stage, kept in this browser | The same, saved on the server; owners are only ever sent the snapshot, the topic and the stage |
| **Print version** is made in the browser from the demo's data | The same page, from the server's data, in the reader's language |
| "Try the demo" signs in as Burak. The email form sends nothing and the sign-in page is a labelled sample | A returning member can enter their address and the code in any browser, or follow the link. Using either invalidates both. |

## What the real build needs

- An ASP.NET Core API and a database (proposed: SQLite) for rooms, people,
  messages, statements, reactions, the queue and private notes.
- The Claude API called from the server only, with the model ID and key read
  from configuration.
- Four prompt-driven jobs, each feeding Burak's queue or his notes: draft a
  reply, propose summary and job-flow changes, translate, write a private
  note.
- Invite links and a way to tell who is who.
- A way for owners to learn a reply has arrived, and for Burak to learn
  something is waiting (open questions 2 and 3).
- Rules for who sees what, enforced on the server: owners never receive
  drafts, proposals or private notes.

## Questions the prototype raises

- With approval on, an owner sees "Sent. A reply may appear here later; there’s no need to
  wait." for as long as Burak takes. Nothing tells them when it arrives.
- Burak's own screens (queue, private notes) are always English and
  have no language switch. On the shared summary his controls stay English
  even when he reads the summary in Turkish.

## Not built

Everything in the PRD's future feature register. In the demo also sharing
between devices, creating a project in the app, notification emails (the "Email me when something is waiting for me" switch is there, but simulated: it saves your choice and sends nothing), exporting
the discussion, and a "request a note" button.
