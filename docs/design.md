# Design direction

The look comes from the reference prototype in `docs/reference/` (the navy
"Idea Discovery Rooms" screens). Take exact colours, spacing and radii from
its source. This file says what to keep, what to change and how each screen
behaves at both sizes.

## Feel
For the signed-out home, follow the [approved welcome page references](design/README.md).

A professional product that is still welcoming to someone with no technical
background. Calm, roomy, clear. Nothing playful, nothing dense.

## Shared layout and cards

Use the welcome page palette and typeface throughout. Keep the white header
and language switch consistent. Mark the active section in the navy sidebar
or the bottom navigation with a line and a tinted background. Align standard
pages to a shared 1088px content width. Keep forms narrow and let the
discussion use the available height.

Use cards for distinct objects or tasks. Give each project one card and
reserve the filled blue action on the consultant list for creating a project.
On the idea page, highlight the owner's next step with a blue top edge.
Keep ordinary explanations and questions in the page flow. In the shared
summary, use one surface per group and dividers between statements. Leave
chat messages in their own bubbles. Use plain text for empty states.

## Keep from the reference
- White and very light blue-grey backgrounds, navy text and headings.
- One blue accent for primary buttons and links.
- A soft amber pill for "Draft · Needs confirmation".
- Rounded cards with thin borders and very soft shadows.
- Simple line illustrations (warehouse, van, pallet) in SVG.
- Navy sidebar on desktop with the project and the three sections.
- Chat bubbles with the writer's name above the text.
- The "Interactive preview" notice while this is a prototype.

## Change from the reference
- **No emoji as icons.** Use one consistent set of line icons everywhere.
- **Remove the "Visual notes" thumbnails.** Replace with one "Print version"
  link.
- **Neutral wording.** Do not say "platform" for the owners' business. The
  middle step of the job flow is a question, not a statement.
- **"Business owner", not "Founder".** Show real display names.
- **Summary actions.** "Right" and "Not right" for owners, with names shown.
  Only Burak has "Confirm".
- **Similar businesses.** Lead each card with how it works in plain words;
  the brand name is a label. Keep "Examples only" visible.
- Fix the duplicated helper line in the Confirmed column.

## Tokens
Define colours, spacing, radii, shadows and type sizes once as CSS variables
and use only those. One font family. Minimum body size 16px on phones.

## Two sizes, both first-class
Check every screen at 390px and 1280px.

| | Phone (390px) | Desktop (1280px) |
|---|---|---|
| Navigation | Bottom bar: The idea, Discussion, Shared summary | Left sidebar |
| Header | One row: project name, language switch, account menu (who is signed in, My projects, email notifications, privacy notice, sign out) | Breadcrumb, status pill, language switch |
| The idea | Single column; diagram stacks vertically | Hero with illustration; cards in a row |
| Discussion | The conversation's topic (or number) once, with a small people button; full-height thread; input fixed at the bottom; participants behind the people button | Thread with participants panel on the right |
| Shared summary | Three groups stacked, each collapsible | Three columns |
| Consultant tools | Review drafts with its count and a Manage menu in one row | Review drafts with its count below the room sections, then the Manage group |

Touch targets at least 44px. The language switch is always visible without
opening a menu. Turkish text is often longer: check buttons and cards in both
languages at both sizes.

## Components to build once and reuse
Card, pill, button (primary, secondary, quiet), message bubble, translation
line, statement card with reactions, job-flow step, participant row, notice
box, language switch, count badge, scene sketch (M3).

## Project home
Keep the project title, introduction and image together on The idea. Give
owners one prominent next step. Keep general guidance under "How this works"
and show project sections as content becomes available. A question preview
uses the published wording and its translation when available. Keep the
discussion and shared summary accessible in the normal navigation.

Show the author of a published question and who can see the reply. An
empty discussion has a starting prompt without a fictional sender. If a
draft exists on this device, say it is unsent and offer to finish it.
Keep the question and feedback actions wide on phones.

## Consultant navigation

Keep People, Edit project, Idea page, Review drafts and AI activity inside
the project. Use the same sidebar on desktop and the same Manage menu and
bottom navigation on phones. Management screens are in English. Returning
to a shared section restores the selected language. Saving or cancelling
an edit returns to the project. Creation and deletion return to the list.

Keep the specialist switch visible. Fold optional AI instructions and
reveal them on validation errors. In AI activity, keep the run status,
requester, time and any failure visible. Put source details under Run details.

## People
Offer Invite someone first. Show members alongside open invitations on
desktop and first on phones. Keep past invitations and join link settings
folded. Hide empty lists and keep a way to check for new requests.
Each member's name opens their actions. Separate removal and account deletion
from sign-in controls. Keep join requests visible even when asking is off.

## Replying
- In the first empty discussion, give the owner a short writing prompt
  outside the message history. The consultant can write the opening or
  explicitly request a draft for review when the assistant is available.
- One message box and one send button. A chosen multiple-choice option shows
  above the box, which then takes an optional note; the button reads
  "Send answer". The question stays where it is.
- "Mention AI" focuses the box and makes clear that everyone in the
  discussion will see the question. Only "Send question" or the usual
  keyboard shortcut sends it, with the same effect as typing `@Lead`.
  Choosing an answer cancels the mention.
- Identify a saved local draft as unsent. If browser storage fails, show the
  owner a warning and keep the text in the composer. The participants list
  also explains who can read replies.
- A reload restores the chosen option with its note in the same conversation.
  Check the option against the loaded question before enabling Send.
  If the option is missing, explain what happened and let the writer change
  or clear the selection before sending. Once a conversation finishes, keep
  the unsent answer there so the writer can copy it or choose "Discard answer". Never move
  its note into the next conversation.
- A new message scrolls the thread only when the reader is at the bottom or has
  just sent one. Otherwise a floating "New message" button appears.

## Message bubble
- Name and role above the text.
- If the message is not in the reader's language: the original text, then a
  lighter line beneath with the translation, marked "Translated" /
  "Çeviri".
- AI messages are visually distinct but not louder than people's messages.

## Customer feedback

On entry, put points needing this owner's feedback first. Keep their order
steady while the owner answers. Count only responses to the current wording.
Keep the consultant's confirmation separate from saved owner feedback.
Omit empty groups for owners. The consultant keeps all groups for editing.
  Before anything is shared, explain that the consultant reviews and shares
  the points or outline. Keep the current page visible during refresh and
  leave an open correction alone until the owner sends or cancels it.

## Statement (shared summary)
- The statement text.
- A status line: "Awaiting confirmation", or who marked it right or not
  right.
- Owners: "Right" and "Not right". "Not right" opens a short text box.
- Burak: "Confirm", "Edit", "Remove".

## Job-flow diagram
Drawn from a list of steps. Each step has who and what, in both languages,
and a flag for "unknown". Unknown steps use a dashed outline and a question
mark. Vertical on phones, horizontal or vertical on desktop, whichever reads
better.

## Scene sketch (M3)
A message-bubble variant in the discussion, from the AI assistant.
- Up to three line drawings in the illustration style, each with its caption
  in the reader's language beneath it (the caption is also the alt text).
- The amber "Sketch · Needs confirmation" pill above the drawings.
- Owners: "Right" and "Not right" for the whole sketch, with names shown, as
  on statement cards.
- Drawings stacked on phones; in a row or stacked on desktop, whichever
  reads better.

## Prototype labelling
While AI and sharing are simulated, say so plainly on screen. Never present
simulated behaviour as real.
