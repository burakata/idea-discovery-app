---
name: dev-loop
description: The single entry point for any change to the Idea Discovery Rooms app, its project content, its seeded demo data or its prompts. Use whenever Burak asks for a new screen, a feature, a fix or a content change.
---

# Dev loop

Goal: one complete, reviewed change, seen working, in one pull request. The main
session leads: it plans, briefs, checks and reports. The **implementer** subagent
writes the app code, so that whoever judges the code did not write it.

## 1. Understand

Read the documents the request touches (CLAUDE.md, "Where to look") and look at
what already exists before thinking about what to add. Read them again even if you
saw them earlier: they change between sessions, and Burak has had to say "check
again, it should be there".

## 2. Plan

Plan the smallest change that works. The plan says:
- which files change, what is reused, and what is new and why;
- what is out of scope, and how we will know it is done;
- the high-risk areas it touches (docs/engineering.md §4);
- its demo data, and a simulated version of anything that needs the server
  (docs/engineering.md §14).

Run scope-guard on any plan that adds or changes behaviour, and fold its verdicts
in. For new UI, build tokens and shared components first, then the screens.

Show Burak the plan and wait for a yes. Ask then whether its ordinary steps may
merge when green (step 8, Merging). A plan may span several pull requests: start
each next one when the previous one has merged, without asking again. When Burak
names exactly what to fix in something already seen ("fix everything"), that is the
yes: state the plan in one line and go.

Record the plan's decisions in docs/decisions.md, as Proposed until Burak has said
yes to them.

## 3. Implement

Start a branch `<type>/<short-name>` from an up-to-date `main`. `<type>` is
`feature`, `fix`, `content`, `docs`, `setup` or `ci`.

The implementer starts with no context, so the brief must stand on its own:

```
Goal: <what and why, in two sentences>
Files: <files to change>
Reuse: <existing components, tokens, strings or actions to build on>
Do not touch: <areas that are out of scope>
High-risk areas involved: <from docs/engineering.md §4, or "none">
Done when: <checks the implementer can run itself>
```

- One implementer at a time for a given set of files.
- The implementer never commits. The lead reads the change and commits it, with a
  message that says why.

**Acceptance tests first.** When a pull request closes an acceptance-test issue
(A01 to A16), in this order:
1. A separate implementer run writes the black-box tests. Brief it only with the
   issue's wording from the PRD and the endpoints or screens involved, never the
   planned code. Otherwise the tests repeat the code's mistakes.
2. The lead commits those tests on their own and confirms they fail.
3. The run that writes the code is told not to edit those test files.
4. code-reviewer checks that they are untouched, or that any change is justified
   (docs/engineering.md §13).

## 4. Review

Run in parallel only the reviewers whose area the change touches. Give each the
brief and the range `main...HEAD`.

| Reviewer | When |
|---|---|
| code-reviewer | Every change |
| security-reviewer | `src/api`, sign-in, membership or roles, AI calls, configuration or secrets |
| owner-tester | `prompts/`, owner-facing text, the idea page content, seeded demo data or the chat flow |
| design-review skill | Layout or styling |
| scope-guard | Again, if the change grew beyond the approved plan |
| Codex (optional) | Sign-in, membership, privacy, deletion or the AI rules, if `codex login status` says it is signed in |

**Codex** is a second opinion from another vendor's model, on Burak's ChatGPT plan,
so it costs no Claude usage. Commit first, then run it in the background:
`codex exec -s read-only --ephemeral -o <scratch file> review --base main`. It sends
the code it reads to OpenAI: never point it at `.env` files,
`tools/deploy.local.psd1` or real pilot data. It has not seen the brief, so check
each finding in the code. In its first test it found a gap both reviewers had
missed.

## 5. Decide without waiting

Burak, 2026-12-06: "we need to speed up". Pull requests had taken three review
rounds, each waiting for an answer that was always "fix all". So:
- **Fix without asking** what breaks a core rule, the brief or the plan
  (must-fix), and whatever else you agree with. The pull request lists what was
  fixed, and what was dropped and why.
- **Ask only real product or scope decisions:** what owners see the AI do, a new
  rule, a change to the PRD.

Save a report Burak should keep under docs/design-review/ and link it.

## 6. Fix

- The implementer makes the fixes; commit them as a new commit on the branch.
- **One confirmation pass, then stop.** Only the reviewers whose area the fixes
  touched look again, and only at the fixes. After that only a must-fix blocks.
  New polish goes into a "Follow-ups" list in the pull request.

## 7. Verify

See the result yourself; do not trust exit codes or a report.
- Run the checks for what changed (CLAUDE.md, "Commands").
- Check the plan's "done when" in the browser. Every UI change works in demo mode
  with no API running: `?as=<person>&lang=<en|tr>` switches person and language.
  Against the API, sign in as each role involved, and as somebody who must be
  refused.
- Look at every screenshot before using it. Reset the demo afterwards.

## 8. Report

Push the branch and open a pull request into `main`; both are part of every task.
Never force-push, and never push to `main`: the "Protect main" ruleset refuses it.
The pull request, and the message to Burak, say what changed, what was verified and
what was not, which decisions were recorded, and what is left.

- Update what the change makes untrue, in the same pull request: README.md first
  (status, what works, how to run it), then PROTOTYPE.md, docs/integrations.md and
  the Commands in CLAUDE.md.
- Read the CI results and the comments. The task is not done until the required
  checks are green.
- A pull request that adds a CI job asks Burak to make it a required check. GitHub
  only holds back what is on that list.
- After the merge, remove the local branch: `git fetch --prune`, then
  `git branch -d <branch>`.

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
no reason to ask; a visible change to the demo is a look Burak has not seen. The
loop ends at the merge: Burak updates the server (docs/deployment.md).

## 9. Learn

When Burak corrects something, write the rule and its reason into
docs/engineering.md or the file it concerns. Before adding a rule, ask whether a
check, a blocked command or a GitHub setting can hold it instead, and what can go
in exchange.
