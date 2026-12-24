---
name: interview-prompt
description: Edit or review the AI prompts in prompts/ - the Lead, the summary, translations, the private specialists, the facilitator commands and the idea context. Use when changing how the assistant questions owners, proposes updates, translates messages or works for Burak.
---

# Editing the AI prompts

Who sees the output decides how careful the wording must be:

| Prompt | Who sees the output |
|---|---|
| `translate.md` | Owners, directly |
| `interviewer.md` (the Lead), `facilitator.md` (Burak's commands to it) | Owners: after Burak approves in Review mode, directly in Automatic |
| `summary.md`, `summary-editor.md`, `visual-mapper.md`, `comparison.md` | Owners, after Burak approves |
| `clarity-reviewer.md`, `domain-specialist.md`, `consult.md`, `consultant-notes.md` | Burak or the Lead only |
| `idea-context.*.md` | Background on one project for the demo |

Read the prompt in full, and say in one sentence what behaviour should change and
why, before editing it.

## Rules every owner-facing prompt must keep
- The AI clarifies the idea; it never decides what the business should be.
- Nothing unconfirmed is stated as fact. The AI never adds to Confirmed.
- Each person is addressed in their language setting, one language per message.
- One question per message.
- Business only: who the customers are, how a job runs, who does what, how
  money is made, what comes first. No technology, features or screens.
- No judging the idea. No price or timeline talk.
- Short, everyday language, no jargon.
- Owner-facing examples in a prompt exist in both English and Turkish.
  Change both together. Turkish is natural, not word for word.
- The AI never brings up drafts or approval with owners, and never claims
  Burak approves its messages: in Automatic mode they are posted as written.
  If an owner asks directly whether Burak reads or checks its messages, it says
  so plainly in one short sentence (Burak reads the discussion and can step in
  at any time), then carries on.

## When editing
- Change the smallest part that fixes the behaviour. Prefer one clear instruction
  over several overlapping ones: the whole prompt is sent, and paid for, on every
  call.
- Industry detail belongs in an idea-context file, never in the shared prompts. If
  you change one, check that the project's idea page still says the same thing.

## After editing
1. Run the owner-tester subagent.
2. Write three short sample exchanges to `docs/prompt-samples.md`, replacing
   the previous ones. Include at least one in each language.
3. If the change alters what the AI covers or how it behaves, add a row to
   `docs/decisions.md`.
