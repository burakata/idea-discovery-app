---
name: design-review
description: Review a screen or the whole app against docs/design.md at phone and desktop width, in English and Turkish. Use before calling any screen finished, after layout or styling changes, and when Burak says something looks amateur or off.
---

# Design review

Judge what is on screen, not the code. Read docs/design.md, start the app and look
at each screen the change touches four ways: 390px and 1280px wide, in English and
in Turkish.

## Taking the screenshots
Start the dev server (`npm --prefix src/web run dev`), then run:

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools/screenshots/review-shots.ps1 -OutDir docs/design-review/screenshots
```

- It takes its list of screens with headless Edge, each from a fresh browser with
  the starting demo data. A name ending in `-full` is the whole page.
- The list misses newer screens (welcome, People, AI activity, the project and idea
  page forms). Take those with `tools/screenshots/shoot.ps1` and add them to the
  list in `review-shots.ps1`.
- Headless Edge sometimes captures a blank page, so look at every image before
  using it.

## What to look for

**First impression.** Does it look like a finished professional product, not a form
or a demo? Is it obvious within five seconds what the screen is for? Is there one
clear main action?

**docs/design.md.** Tokens only for colours, spacing, radii and shadows. One icon
style, no emoji. Shared components, not one-offs. Unconfirmed content is visibly
marked.

**Phone.** Nothing overflows or scrolls sideways. Text at least 16px, touch targets
at least 44px. The message box stays reachable above the keyboard. The bottom bar
shows the three sections.

**Desktop.** No very long lines, and no narrow strip in an empty page. Nothing
important is available at one size and missing at the other.

**Language.** The switch is visible without opening a menu. Turkish labels fit. No
screen mixes languages, apart from a message with its translation.

**Content.** No jargon, no "platform", nothing unconfirmed stated as fact. Real
looking names and messages. Simulated behaviour is labelled as simulated.

## Fix, then report
Fix what is plainly wrong first, at most two rounds, and look again. First looks
have too often felt amateur, and Burak should not have to say so. App code goes
through the implementer (dev-loop). Matters of taste, and anything that changes what
the product does, go to Burak before they change.

Then show the final screenshots, with what was fixed, what is still weak in order of
how much it hurts the first impression, and the three changes that would improve the
look most. If Burak asked only for a review, change nothing and report.
