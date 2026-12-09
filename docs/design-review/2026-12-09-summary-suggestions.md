# Design review: summary suggestions (summary part 2, PR 2)

2026-12-09, demo build, checked in the app's browser at 1280px (English) and
375px (English and Turkish), as Burak and as an owner (Elif).

## What was checked
- **Burak's queue:** the "Summary suggestions" card, "Suggest summary
  changes" (writing, then the result), a reworded suggestion, an answered
  open question, Edit (both languages and the group), Approve, and "Nothing
  more to suggest" after a second ask. The count badge counts the chat
  draft and the suggestions.
- **Shared summary as Burak:** "From the discussion" under statements opens
  the cited message, written in Turkish, with its English translation
  beneath it. The header's "Draft · Needs confirmation" pill now shows.
- **Shared summary as an owner (Turkish, phone):** no suggestion and no
  source list. An approved suggestion shows as an ordinary early
  interpretation.
- **Phone:** nothing scrolls sideways at 375px; the buttons stay at full
  size.

## Problems, worst first
1. **"From the discussion" does not look clickable.** It reads as a heading
   under the reactions.
   - **Fix:** a quiet button with a chevron and the number of messages
     ("From the discussion · 1 message"), with a 44px target.
2. **A second ask silently replaces the waiting suggestions.** Burak loses
   suggestions he has not read.
   - **Fix:** when suggestions are waiting, ask first ("This replaces the 2
     suggestions waiting"), as turning the assistant Off does for a waiting
     draft.
3. **A source's translation sits under a divider.** It reads as part of the
   card, not of the quoted message.
   - **Fix:** attach the translation line to the quote, with no divider.

## Noted, not a problem
Burak's queue has no EN | TR switch on phones. This was already the case:
his own pages are English only (`strings/consultant.ts`).

## The three changes that would help most
The three fixes above, in that order.
