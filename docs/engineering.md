# Engineering principles

Read this before working on the app. It holds only what agents get wrong on
this project. Each principle says what to do and why, so that you can judge the
cases it does not name. The numbers are fixed, because code and other files refer
to them: add a new principle at the end. Remove one that no longer earns its
place.

## 1. Make the smallest, sharpest change

Change only what the task needs. Prefer one more parameter or line in existing
code over a new component, hook or file. Name a rare edge case in your report
instead of building for it.

**Why:** a change that guards against everything is long to review and hides the
real change.

**Seen here:** a "fix everything" pass turned every fixed size into a design
token, which docs/design.md does not ask for.

## 2. Reuse before you add

Look for an existing one first:
- components: `src/web/src/components/`
- tokens: `src/web/src/styles/tokens.css`
- strings: `src/web/src/strings/`; email texts:
  `src/api/IdeaDiscovery.Api/Mail/Templates/`; languages:
  `src/web/src/languages.ts` and the API's `Languages`
- data changes: actions in `src/web/src/state/store.tsx`

Two similar pieces of code are fine. Extract a shared one on the third, and only
if all three change for the same reason.

**Why:** agents lean towards writing new code. A second version of something
doubles what has to stay in step, here often in two languages. Abstracting too
early costs as much: it ties together code that would have changed apart.

## 3. Stay inside the brief

If you must change a file the brief does not name, say which and why. Never tidy
unrelated code in the same change.

**Why:** unrelated edits are where regressions hide, and a reviewer cannot tell
an intended change from an accidental one.

## 4. Take extra care in the high-risk areas

Name it in your report whenever a change touches:
- `prompts/`: what the AI says to owners. owner-tester must run afterwards.
- The approval and confirmation rules: nothing the AI writes reaches owners
  unapproved, and only Burak moves a statement to Confirmed.
- The language rules: both languages, translations beneath messages.
- Seeded demo data that is shown as the owners' own words.
- Who can see or change what: sign-in, membership and roles, and the project and
  conversation scoping of queries (§10, §11).

**Why:** these are the product's core promises, and breaking them does not break
the build. Nothing fails; owners are simply misled.

**Seen here:** a seeded statement started as Confirmed before the third owner had
even joined.

## 5. Meet the intent, not only the wording

Check the result against why the task exists. A proposed statement must say no
more than the words it rests on. A finished screen must look right, not only
build.

**Why:** "technically correct" work passes every check and still misleads the
owners or embarrasses Burak in front of them.

**Seen here:** seeded summary proposals quoted an owner but claimed more than the
quote said.

## 6. Verify by looking at the result

Report something as done only after seeing the outcome: the build and tests for
code, the screen or a screenshot for anything visible. Say plainly what you did
not check.

**Why:** a passing build or a zero exit code hides blank pages, wrong data and
broken layouts. Blank screenshots were nearly reported as taken here.

## 7. Check data only where it comes in

Validate and handle errors where data enters: API responses, Claude's answers and
translations, saved demo data, the parsing of `prompts/*.md`, address parameters.
Inside the app, trust the types.

**Why:** checks everywhere add code without catching more. Real failures come from
the edges.

**Held by a test:** the demo reads its opening message, example questions and
pausing reply from `prompts/interviewer.md`, and `src/web/src/demo/script.test.ts`
fails if they can no longer be found.

## 8. Keep the store as the one door to the data

Screens read and change data only through the store (`useStore`, `dispatch`). Only
`src/web/src/state/` touches local storage or calls the API.

**Why:** the same screens run on the demo's local storage and on the real API. If
a screen knows where its data lives, one of the two breaks.

## 9. Test the rules, not the markup

Test what fails silently: access and scoping, approval and confirmation, the
prompt parser, language fallbacks. Do not snapshot components; design-review
covers how things look.

**Why:** those rules are cheap to test and invisible when broken. Markup changes
often, and its tests mostly break for no reason.

A new test must fail when the behaviour it covers breaks. Break the behaviour for
a moment to see it, or show why the test cannot pass without it.

## 10. Deny by default

Every API endpoint checks on the server that the user is signed in, is a member of
the project and has the right role, before it reads or changes anything. Access
comes from an explicit rule: an endpoint without one refuses. Hiding a button in
the client is not a check. Each endpoint gets a test that a non-member is refused,
and that an owner is refused anything only Burak may see.

**Why:** a missing check breaks nothing visible. An owner simply sees another
project, a draft or a private note. PRD §3 and §10 require this; A09 and A15 test
it.

## 11. Scope every query to its project and conversation

Every query for project data filters by the project, and by the conversation where
the data belongs to one, using the ids the access check approved. Never trust an
id from the request body on its own. Private data (drafts, specialist results,
agent activity, private notes) is also filtered by who may see it. The same holds
for what is sent to the AI: only the current project's material.

**Why:** one unscoped query puts one project's owners' words in front of another
project's owners. PRD §9 and §10 require this; A16 tests it.

## 12. Configure what varies, not everything

Read from configuration what differs between deployments or providers: the email
service, the AI provider and model, hosting settings and secrets. A setting that
switches off a safety rule, such as a development-only email sender, is refused
outside Development.

People join through personal invitation links or requests Burak approves.
Returning members use a personal link, or the short-lived code in the sign-in
email they asked for. Both spend the same one-time credential on the server. Never
put a code in an address or send credentials between tabs, and keep the demo's
simulated sign-in out of the API build.

**Why:** providers can change without a code change (Burak, 2026-11-20). A setting
nobody changes is untested code.

## 13. Never weaken a test to make it pass

Do not remove or loosen an assertion, skip or delete a case, or change an expected
value to match what the code produces, unless the brief asks for it. Name every
change to an existing test's assertions, cases or expected values in your report,
with the reason.

**Why:** the implementer writes both the code and its tests, so a green run can
mean only that the two agree with each other. A weakened test passes every check
and protects nothing.

**Seen here:** an open-endpoints test could pass while seeing no endpoints at all,
and a prompt-reader test proved two lines when the demo seeds three.

## 14. Every UI change works in demo mode

Every screen and feature works with no API and no database: it comes with demo
data, and anything that needs the server (sign-in, AI, email) has a simulated
stand-in. This holds in every phase. See the GitHub Pages row in
docs/decisions.md.

**Why:** friends and reviewers try the app through the published demo
(https://burakata.github.io/idea-discovery-app/). A screen that renders only when
the API answers breaks it silently: the build passes and the page is empty.

## 15. One place knows the languages; text lives in files

Only `Languages` in the API and `src/web/src/languages.ts` in the client know which
languages exist, the default and the fallback. No other code compares language
codes or picks a column by language: bilingual project fields are read through one
lookup (`project.Title(language)`). Owner-facing text lives in files: the web
strings, `prompts/` and the email templates (§2). Adding a language means adding
files and one entry in the list, not a class per language: languages differ in
text, not in behaviour.

**Why:** Burak, reviewing the API: "What if we want to add more languages? … These
contents should be in files." A language check copied into many places breaks
silently when one is added. `language == "tr"` once stood in five places in the
email code.
