---
name: dev-loop
description: The single entry point for any change to the Idea Discovery Rooms app, its project content, its seeded demo data or its prompts. Runs understand, plan, implement, review, decide, fix, verify, report and learn. Use whenever Burak asks for a new screen, a feature, a fix or a content change.
---

# Dev loop

Burak's way of working, written down once so he does not have to repeat it
in every request. The lead (the main session) runs the loop. Since
2026-11-19 the lead does not write app code: the **implementer** subagent
does. Rules live in CLAUDE.md and docs/design.md; principles in
docs/engineering.md.

## 1. Understand

- Read CLAUDE.md, and the documents the request touches: the Phase 1 PRD
  (`docs/prd/Idea_Discovery_Rooms_Phase_1_PRD.md`),
  docs/design.md, docs/decisions.md, `prompts/`, docs/reference/.
- Read them again even if you saw them in an earlier session. They change
  between sessions, and Burak has had to say "check again, it should be
  there".
- Look at what already exists before thinking about what to add: components,
  tokens, strings, store actions, project configs. Use the Explore subagent
  for wide searches.
- If a requirement is unclear, ask Burak. Do not assume.

## 2. Plan

- Plan the smallest change that works, built on what exists.
- The plan names:
  - the files to change;
  - what is reused, and what is new and why;
  - what is out of scope;
  - how we will know it is done.
- For new UI, order the work: tokens and shared components first, then the
  screens.
- A change that adds or changes a screen or a feature includes its demo
  data, and a simulated version of anything that needs the server (sign-in,
  AI, email), so it works in demo mode (docs/engineering.md §14).
- Run scope-guard on any plan that adds or changes behaviour. Fold its
  verdicts into the plan.
- Show Burak the plan and wait for approval. A plan may span several pull
  requests: once he approves it, start each next one as soon as the previous
  one merges, without asking again (Burak, 2026-12-07). With the plan, ask
  once whether its ordinary steps may merge when green (step 8, Merging).
  - Exception: when Burak names exactly what to fix from something he has
    already seen ("fix everything", "fix seed data"), his request is the
    approval. State the plan in one line and go.
- Record every decision the plan makes in docs/decisions.md, as Proposed.

## 3. Implement

Every task gets its own branch, cut from an up-to-date `main`:

```
git switch main
git pull --ff-only
git switch -c <type>/<short-name>
```

`<type>` is `feature`, `fix`, `content`, `docs`, `setup` or `ci`. Never
commit to `main`.

Brief the implementer. It starts with no context, so the brief must stand on
its own:

```
Goal: <what and why, in two sentences>
Files: <files to change>
Reuse: <existing components, tokens, strings or actions to build on>
Do not touch: <areas that are out of scope>
High-risk areas involved: <from docs/engineering.md section 4, or "none">
Done when: <checks the implementer can run itself>
```

- One implementer at a time for a given set of files.
- Owner-facing text: the implementer follows the ui-copy skill.
- The implementer never commits. When it reports, the lead commits its change
  to the task branch, with a message that says why.

**Acceptance tests first.** When a pull request closes an acceptance-test
issue (A01 to A16):
1. A separate implementer run writes the black-box tests first. Brief it
   only with the issue's wording from the PRD and the endpoints or screens
   involved, never the planned code.
2. The lead commits those tests on their own and confirms they fail.
3. The implementer run that writes the code is told not to edit those test
   files.
4. code-reviewer checks they are untouched, or that any change is justified
   (docs/engineering.md §13).

A separate run already starts with its own context, so no extra agent is
needed. Propose one only if this proves not to be enough.

## 4. Review

Run in parallel only the reviewers the change needs. Skip a reviewer whose
area the change does not touch:

| Reviewer | When |
|---|---|
| code-reviewer subagent | Every change. Give it the brief and the range `main...HEAD` |
| security-reviewer subagent | Changes to `src/api`, sign-in, membership or roles, AI calls, configuration or secrets. Give it the brief and the range `main...HEAD` |
| owner-tester subagent | Changes to `prompts/`, owner-facing text, the idea page content, seeded demo data or the chat flow |
| design-review skill | Changes to layout or styling: 390px and 1280px, English and Turkish, with screenshots |
| scope-guard subagent | Again, if the change grew beyond the approved plan |
| Codex second opinion (optional) | Changes to sign-in, membership, privacy, deletion or the AI rules, and only if `codex login status` says it is signed in. See below |

**Codex second opinion.** OpenAI's Codex CLI, signed in with Burak's ChatGPT
plan, so it costs no Claude usage. From the task's worktree, after committing:
`codex exec -s read-only --ephemeral -o <scratch file> review --base main`
(run it in the background; it takes a few minutes). It sends the code it reads
to OpenAI, so never point it at `.env` files, `tools/deploy.local.psd1` or real
pilot data. Sort its findings like the others, and check each one in the code
before fixing: it reviews the diff without the brief. In its first test it
found a real gap that the code and security reviewers had missed.

Sort the findings:
- **must-fix:** breaks a core rule, the brief or the plan;
- **worth considering;**
- **noise:** drop it.

## 5. Decide without waiting

Burak, 2026-12-06: "we need to speed up". Each pull request had taken three
review rounds, and waited on him after every round, though he always
answered "fix all". So:
- **Fix without asking.** The lead fixes the must-fix and the worth-considering
  findings it agrees with, without stopping for Burak. It lists what it fixed
  and what it dropped, with a reason, in the pull request description.
- **Ask only real product or scope decisions.** What owners see the AI do, a
  new rule, a change to the PRD. Ask one at a time, with a recommendation.
- Save reports Burak should keep under docs/design-review/, and link them in
  the pull request.

## 6. Fix

- Send the fixes to the implementer, and commit them as a new commit on the
  task branch.
- **One confirmation pass, then stop.** Run again only the reviewers whose area
  the fixes touched, and ask them to check the fixes, not to re-review the
  whole change. After that pass only must-fix findings block the pull
  request. Any new polish goes into a "Follow-ups" list in the pull request
  description, for a later change. Never start a third round for wording.

## 7. Verify

The lead checks the result itself:
- The checks for what changed pass locally:
  - `src/web`: `npm --prefix src/web run build:demo` and
    `npm --prefix src/web run build:api`;
  - `src/api`: `dotnet build` and `dotnet test`;
  - docs: `powershell -File tools/check-doc-links.ps1`;
  - the tests, once they exist.
- The app does what the plan's "done when" says. Check it in the browser:
  - in the demo configuration, `?as=<person>&lang=<en|tr>` switches person
    and language, and Reset demo gives fresh data;
  - against the API, sign in as each role the change involves, and as
    someone who must be refused;
  - every UI change also in demo mode, with no API or database running.
- Look at every screenshot before using it. Do not trust exit codes.
- Reset the demo afterwards so Burak starts from fresh data.
- After the pull request is open (step 8), its required CI checks must be
  green before you tell Burak the task is done. If one fails, fix it in a
  new commit on the branch.

## 8. Report

Push the task branch and open a pull request into `main`. Burak chose this on
2026-11-19, so committing to the task branch, pushing it and opening the pull
request are part of every task. Who merges is under Merging, below.

The pull request description, and the message to Burak, say:
- what changed;
- what was verified, and what was not;
- which decisions were recorded;
- what is left.

Keep `README.md` up to date. When a change alters what it says (the status,
what works, how to run it, what is where), update it in the same pull request
(Burak, 2026-11-27).

Rules:
- Never push to `main` directly. Never force-push.
- `main` only accepts a pull request whose required CI checks pass
  (`.github/workflows/ci.yml`, "Protect main" ruleset). When a change adds a
  CI job, such as tests or the API build, the same pull request asks Burak to
  add it to the ruleset's required checks.
- Without the GitHub command-line tool (`gh`), push the branch and give
  Burak the link to open the pull request:
  `https://github.com/burakata/idea-discovery-app/compare/main...<branch>?expand=1`
- The next task starts from `main` again, after the merge. GitHub
  deletes the merged branch; remove the local copy with `git fetch --prune`
  and `git branch -d <branch>`.

### Merging

By risk (Burak, 2026-12-24):
- **Without asking:** a change that only describes things or only adds tests,
  such as the README, notes, or the record of a decision Burak has already
  made. All checks are green and no review comment is open. Say afterwards
  what was merged.
- **Once, with the plan:** whether the plan's ordinary steps may merge when
  green. That yes ends with the plan.
- **Always ask:** access, personal or stored data, deletion, money, AI
  prompts, anything that publishes, a look Burak has not seen, what the
  product should do (the PRD), and the rules, permissions and checks Claude
  works under (CLAUDE.md, `.claude/`, docs/engineering.md, `.github/`).
- If in doubt, ask. Say in one line what could go wrong and what was checked.
- "Merge" from Burak means: once the checks are green.

Every merge also rebuilds the public demo and the server images. That alone is
no reason to ask; a visible change to the demo is a look he has not seen.

## 9. Learn

- If Burak corrected anything during the loop, write the principle, its what
  and its why, into docs/engineering.md, or into the agent file it concerns.
- Every few changes, trim steering that no longer earns its place.

## Not in the loop yet

- **Deployment:** Burak updates the server himself (`docs/deployment.md`);
  the loop ends at the merged pull request.
- **Feature flags and monitoring.**
- **A reviewer from another vendor's model:** waiting for Burak's decision.
  It would send code to that vendor.
