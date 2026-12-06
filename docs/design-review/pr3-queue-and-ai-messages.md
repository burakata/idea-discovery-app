# Design review: M2a PR 3, the queue and AI messages

Date: 2026-12-06. Branch `feature/lead-queue-client` (commit db24211), demo build
on http://localhost:5173. Reviewed against docs/design.md with the design-review
skill. Nothing was fixed.

## How it was checked

- Headless Edge shots with `tools/screenshots/shoot.ps1`, each from a fresh
  browser and fresh demo data, in `screenshots/pr3/`. Phone shots are 390x844
  at double resolution; `-full` shots use a tall frame.
- Several phone shots first came out blank or stuck on "Loading…" and were
  retaken until they rendered. Every image below was looked at.
- The states that need a click (an owner's message just sent, the phone
  participants sheet, "Ask the Lead" answered and refused, a draft replying to
  a Turkish message) were taken in the app's browser pane at 390x844. Those
  are the `browser-*.jpg` files. The demo was reset afterwards.
- Burak's queue is English only by decision (docs/decisions.md, 2026-11-16),
  so its TR shots are the same as its EN shots, and they show no language switch.
- Not checked: hover and focus states, the message box above a real phone
  keyboard, the queue's "writing", "failed", "no reply" and "moved on" states
  (the demo has no way to show them), any browser but Edge.

## Burak's queue

<img src="screenshots/pr3/queue-390-en.png" width="180"> <img src="screenshots/pr3/queue-390-tr.png" width="180"> <img src="screenshots/pr3/queue-1280-en.png" width="380"> <img src="screenshots/pr3/queue-1280-tr.png" width="380">

Whole page: [390 EN](screenshots/pr3/queue-390-en-full.png),
[390 TR](screenshots/pr3/queue-390-tr-full.png),
[1280 EN](screenshots/pr3/queue-1280-en-full.png),
[1280 TR](screenshots/pr3/queue-1280-tr-full.png).
A draft replying to Elif's Turkish message: [390](screenshots/pr3/browser-390-queue-turkish-reply.jpg).

### Must fix

1. **The owner message a draft replies to has no translation.** After Elif
   writes in Turkish, the draft card shows "Replying to Elif Yıldız" and her
   Turkish text with nothing beneath, while the draft itself does get a
   "Translated" line. This breaks the message rule in docs/design.md (a
   translation beneath any message not in the reader's language).
   Smallest fix: show the same `TranslationLine` under the quoted message,
   using the message's own translation.
2. **The "Send chat replies automatically" switch is 52x30px on phones.** Under
   the 44px touch target. It is old code moved into `QueueDemo.tsx` and
   demo-only, but it is still on this screen. Smallest fix: give the switch
   a 44px-tall hit area (padding or a label around it), or make the whole
   row the control.

### Worth considering

3. **The draft card touches the card below it.** There is about 2px between
   the draft card and the first summary proposal, and about 18px between the
   other cards (1280 full, y≈665 and y≈1110). It shows at both widths and
   makes the two cards read as one block. Smallest fix: give the draft card
   the same bottom margin as the proposal cards, or put both in the same
   stack with one gap.
4. **A later feature is the first thing on the page.** The demo-only automatic
   switch, labelled "A later feature", sits above the real draft and takes
   most of the first phone screen. On a phone the draft's Approve button is
   below the fold. Smallest fix: move the switch below the drafts and
   proposals, next to the script note.
5. **The quoted message and the draft look the same.** Both are pale blue
   boxes one above the other, and only the draft has no label. The summary
   cards below say "Now" and "Proposed". Smallest fix: a small label above
   the draft ("Proposed reply"), or show the quoted message as a quiet
   quotation with a left rule and no box.
6. **The count and the cards do not match.** The badge says 3 (the draft
   plus two demo proposals) and the page shows three cards, which is right.
   But after a second draft arrives only the newest is shown, while the badge
   counts both: in the browser it said 4 with three cards showing, and
   rejecting the newest uncovered the older one. Smallest fix: count only the
   drafts that are shown, or say "1 more draft" under the card.

## Discussion as Burak

<img src="screenshots/pr3/discussion-burak-390-en.png" width="180"> <img src="screenshots/pr3/discussion-burak-390-tr.png" width="180"> <img src="screenshots/pr3/discussion-burak-1280-en.png" width="380"> <img src="screenshots/pr3/discussion-burak-1280-tr.png" width="380">

Whole thread: [1280 EN](screenshots/pr3/discussion-burak-1280-en-full.png).
After "Ask the Lead": [sent](screenshots/pr3/browser-390-burak-ask-sent.jpg),
[refused, a draft already waits](screenshots/pr3/browser-390-burak-ask-refused.jpg).

Buttons are 44px tall, text 16px, nothing scrolls sideways at 390px.

### Must fix

7. **The thread is no longer full-height on Burak's phone.** The new row of
   buttons ("Ask the Lead", "Finish conversation") adds about 48px. After an
   ask, the answer adds about 40px for the sent line or 74px for the refusal
   notice, and it stays until he leaves the page. The thread is then
   216px of an 844px screen (measured), about a quarter. design.md asks for
   a full-height thread on phones. Smallest fix: put both actions in one
   "More" button next to "Participants" on phones, and let the ask's answer
   go away after a few seconds or show it as a toast.

### Worth considering

8. **"Ask the Lead" is English beside Turkish.** In TR, "Ask the Lead" sits
   next to "Görüşmeyi bitir", which is translated, though both are Burak-only.
   The same goes for the sent line, "Asked. The draft will appear in Waiting
   for you." The decision allows Burak's own controls to stay English, but
   one English button in a row of Turkish ones looks like a bug. Smallest
   fix: give it a Turkish string like "Finish conversation" has, or keep both
   in English.
9. **"Lead" is a new word on screen.** Everything else says "assistant" ("AI
   assistant", "What the assistant proposes"). Smallest fix: "Ask the
   assistant" or "Ask for a draft".
10. **The refusal does not link to the queue.** "A draft is already waiting in
   your queue." is an amber notice with no link, while the sent line links to
   "Waiting for you". Smallest fix: the same link in the refusal.
11. **The pressed "Ask the Lead" button stays pale blue after the answer.**
   Probably the focus style, but it reads as still busy. Check it once
   focus states are reviewed.

## Discussion as an owner

<img src="screenshots/pr3/discussion-390-en.png" width="180"> <img src="screenshots/pr3/discussion-390-tr.png" width="180"> <img src="screenshots/pr3/discussion-1280-en.png" width="380"> <img src="screenshots/pr3/discussion-1280-tr.png" width="380">

Whole thread with the AI messages: [390 EN](screenshots/pr3/discussion-390-en-full.png),
[1280 EN](screenshots/pr3/discussion-1280-en-full.png).
After-send line: [390 EN, Tom](screenshots/pr3/discussion-390-en.png),
[390 TR, Tom](screenshots/pr3/discussion-390-tr-tom-sent.png),
[1280 TR, Tom](screenshots/pr3/discussion-1280-tr-tom-sent.png),
[390 TR, Elif after sending](screenshots/pr3/browser-390-tr-elif-after-send.jpg).
Participants sheet on a phone: [390 TR](screenshots/pr3/browser-390-tr-participants-sheet.jpg).

The after-send line shows in both languages, fits on one line at 390px and is
16px on phones. The AI row is in the desktop panel and in the phone sheet, in
both languages.

### Must fix

None.

### Worth considering

12. **AI messages hardly differ from people's messages.** The AI bubble is
    `#eef5ff` and other bubbles are `#f3f6fc`, too close to tell apart on
    screen. Only the sparkle avatar and the "Scripted example" pill show
    which is which. design.md asks for AI messages to be "visually distinct but
    not louder". Smallest fix: a slightly stronger AI tint or border token
    (for example a 3px blue-grey left rule), changed once in `tokens.css`.
13. **"Participants 4" opens a list of five.** The count leaves out the AI
    assistant, which is now the fifth row of the sheet and the panel. Smallest
    fix: count the rows that are shown, or show the assistant under its own
    small heading so 4 clearly means people.
14. **The after-send line floats on the right.** It is right-aligned, in
    italics and grey, under the owner's own bubble. It reads well, but at
    1280px it sits at the far right edge of the thread, apart from the bubble
    it belongs to. Smallest fix: align it with the right edge of the bubble
    rather than the thread.

## Not from this PR, seen on the way

- Burak's phone link strip (People, Waiting, Notes, Projects) cuts the fourth
  chip off at the right edge. It scrolls inside the strip, so the page does
  not scroll sideways, but the cut chip looks broken. It was the same before
  this PR.

## The three changes that would improve the look most

1. **Give Burak's phone thread its height back** (7): one "More" button for
   Ask and Finish, and a short-lived answer to the ask.
2. **Make AI messages recognisable** (12): one token change so owners can tell
   the assistant from a person at a glance.
3. **Tidy the queue's first screen** (3, 4, 5): the draft first with a
   "Proposed reply" label, the later-feature switch moved down, and even gaps
   between cards.

## Confirmation pass (9bb9ecb)

Date: 2026-12-06. Demo build on http://localhost:5173, the queue as Burak and the
discussion as Burak, Tom (EN) and Elif (TR), at 390px and 1280px. Headless Edge
shots and browser-pane shots (`browser-*.jpg`, and the 390px `.jpg` shots where
headless Edge stayed on "Loading…") are in `screenshots/pr3-confirm/`. Every
image was looked at. The demo was reset afterwards. Nothing was fixed.

<img src="screenshots/pr3-confirm/queue-390-en.jpg" width="180"> <img src="screenshots/pr3-confirm/browser-390-burak-more-menu.jpg" width="180"> <img src="screenshots/pr3-confirm/browser-390-burak-ask-refused.jpg" width="180"> <img src="screenshots/pr3-confirm/discussion-390-en.jpg" width="180">

| # | Finding | Result |
|---|---|---|
| 1 | Quoted owner message has no translation | **Not verifiable in the demo.** The quote now renders a translation line when the message has one, but a typed demo message never has one (Elif's new message shows untranslated to Tom too), so the card still shows her Turkish alone ([390](screenshots/pr3-confirm/browser-390-queue-turkish-reply.jpg)). Check against the API. |
| 2 | Automatic switch under 44px | Fixed: 52x44px. |
| 3 | Draft card touches the next card | Fixed: 16px between all cards. |
| 4 | Later feature first on the page | Fixed: the switch is last; Approve is on the first phone screen. |
| 5 | Quoted message and draft look alike | Fixed: the quote is plain text with a left rule; the draft keeps its box. |
| 6 | Count and cards do not match | Fixed: badge 3, three cards; a second owner message makes no second draft. |
| 7 | Burak's phone thread not full-height | Fixed in effect: the answer to an ask is a toast over the thread that goes after 8 seconds, and the thread is 290px (was 216px). The "More" button has its own 53px row rather than sitting beside "Participants" (owners' thread: 403px). |
| 8 | "Ask the Lead" English beside Turkish | Partly: the menu items are Turkish ("Yapay zekâ yardımcısına sor", "Görüşmeyi bitir"), but both toasts stay English in TR ([sent](screenshots/pr3-confirm/browser-390-tr-burak-ask-sent.jpg)). |
| 9 | "Lead" on screen | Fixed: "Ask the AI assistant". |
| 10 | Refusal has no queue link | Fixed: "Waiting for you" link. |
| 11 | Button stays pale blue | Fixed: "More" returns to normal when the menu closes. |
| 12 | AI bubble hard to tell apart | Fixed: bluer tint and border, clear at both widths ([390 full](screenshots/pr3-confirm/discussion-390-en-full.png)). |
| 13 | "Participants 4" lists five | Fixed: "Participants 5" / "Katılımcılar 5", five rows. |
| 14 | After-send line floats right | Fixed: left-aligned with the composer, both widths and languages ([TR](screenshots/pr3-confirm/browser-390-tr-elif-after-send.jpg)). |

### New

Must fix: none.

Follow-up:
- The toasts after "Ask the AI assistant" are English in TR (finding 8's remainder):
  give `consultant.discussion.asked` and the refusal Turkish strings, or keep the
  menu English too.
- "Yapay zekâ yardımcısına sor" wraps onto two lines in the menu at both widths
  ([1280](screenshots/pr3-confirm/browser-1280-tr-burak-more-menu.jpg)). Let the
  menu grow to its longest item.
- On Burak's phone, "More" could share the "Active" pill's line under
  "Participants" to give the thread its 53px back.
