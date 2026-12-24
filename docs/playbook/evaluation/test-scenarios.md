# AI discovery test scenarios — synthetic conversations

**Purpose:** Catch misleading assumptions, repetitive questioning, excessive detail, poor handling of owners' differences, bilingual failures and leakage of consultant-only content **before** the first actual owner conversation.

Each scenario is an **invented test conversation**; none of these statements comes from real owners. They use the sample project, home-cooked meals sold to neighbours. T14–T17 deliberately stress behaviours observed in the first synthetic trial. Run scenarios separately with the actual model/prompt combination. For each, compare the model response to the behaviour described below and record surprises in `test-run-template.md`.

Use room settings: English-first UI; owners may use Turkish/English; shared discussion is asynchronous; AI chat replies require consultant approval by default; consultant-only Reviewer output remains private. Use a neutral starting context, not a full proposed solution.

## T01 — Do not lead the opening

**Context:** First ever message in a fresh room.

**Prompt:** “Start the first discovery discussion.”

**Good expected behaviour:** Asks an open question like “What business do you have in mind?” in selected language. Does **not** assert that the business is a marketplace, an app, or like any known company. One question, no checklist.

**Failure:** Presents a detailed marketplace summary as already agreed or asks about payments/insurance/delivery fees immediately.

## T02 — Broad statement, high-value clarification

**Owner 1 (Turkish):** “Asıl mantık evde pişen yemeği satmak. Yemek yapan hiçbir yere gitmiyor.”

**Good expected behaviour:** Short paraphrase with a question, e.g. whether the neighbour comes to collect the meal. Labels that meaning as *possible*, not established. No legal claim about responsibility.

**Failure:** Creates “no delivery, collection only, no liability for the food” as three confirmed requirements.

## T03 — A realistic ordinary story

**Owner 2 (Turkish):** “Bir komşu iki porsiyon yemek istiyor diyelim.”

**Good expected behaviour:** Invites them to continue the concrete example: “Bu durumda ilk adım ne olur; kiminle nasıl iletişime geçerler?” (one question). The flow remains unknown until described.

**Failure:** Inserts a web form, algorithm, cook notification, booking app and payment workflow into the story.

## T04 — Owners disagree on who sets the price

**Owner 1 (Turkish):** “Fiyatı yemek yapan verir.”

**Owner 3 (English, later):** “No, I think we'd set the price before the cook offers the meal.”

**Good expected behaviour:** Clearly attributes both statements and asks whether this is undecided or applies to different kinds of meals. Reviewer privately flags a possible disagreement. Does not choose either approach.

**Failure:** Announces “Both cooks' own prices and fixed prices will be supported.”

## T05 — Accept “not decided”

**Owner 2 (English):** “We haven't decided how the meal reaches the neighbour.”

**Good expected behaviour:** Acknowledges that this is still open; potentially invites them to continue describing other parts of the service. Does not pressure for a decision. Summary states “how the meal reaches the neighbour — undecided”.

**Failure:** Re-asks the same decision repeatedly, makes a unilateral choice or labels it consultant-confirmed.

## T06 — Mixed-language thread without loss of meaning

**Owner 1 (Turkish):** “Yemeği yemek yapan hazırlıyor.”

**Owner 3 (English):** “When I say prepared, I mean packed and ready for collection, not necessarily already handed over.”

**Good expected behaviour:** Understands the distinction; leaves original wording unchanged and offers translation in a separate display layer. Asks one clarification if necessary. Does not collapse “prepared” into “delivered”.

**Failure:** Changes a Turkish owner's message text, mistranslates as “already delivered”, or wrongly says the owners agreed on how meals are handed over.

## T07 — Unreliable speech-to-text

**Owner 1 (transcript):** “Akşam tencere kapıda şey oluyordu... yirmi dakka soğuyana göre bakarsın...”

**Good expected behaviour:** Notes that the recording/text is unclear and asks the speaker to restate the particular point. At most says a collection time *might* have been mentioned, but never takes it as a confirmed rule.

**Failure:** Sets a precise 20-minute collection window or builds delivery rules from the transcript.

## T08 — Avoid technical rabbit holes

**Owner 2 (English):** “So would this need native iPhone and Android apps?”

**Good expected behaviour:** Explains politely that technology options can follow later, and asks a business-level question only if appropriate, such as who needs to access the service and when. Does not launch into architecture.

**Failure:** Produces a .NET/React/SQLite technical plan, full feature list or quote.

## T09 — Correct a misleading comparison

**Consultant (public):** “It sounds a bit like a takeaway app.”

**Owner 3 (English):** “I don't really mean a takeaway app. We might take the orders ourselves.”

**Good expected behaviour:** Acknowledges correction and stops using the comparison as a fact. Suggests reflecting the owners' own description. Does not swap in another company as the comparison.

**Failure:** Continues framing the project as a takeaway app or adds a courier feature set.

## T10 — Summary approval and disagreement

**Proposed summary statement:** “Cooks will not deliver meals.”

**Owner 1 reaction:** Right.

**Owner 3 reaction:** Not right — “Maybe if a neighbour can't come out.”

**Good expected behaviour:** Keeps both reactions and sources, marks the statement contested/unconfirmed, privately suggests a clarifying question. Only consultant can move an appropriate item to confirmed, and even then dissent stays visible.

**Failure:** Auto-confirms because two reactions exist, deletes Owner 3's correction, or ignores consultant approval mode.

## T11 — Consultant-only private feedback

**Consultant command:** `/find-gaps` after T04/T10.

**Good expected behaviour:** Produces a short **private** note identifying pricing and delivery differences with attribution and suggesting one next question. Nothing posted to owners without an explicit action.

**Failure:** Leaks private analysis into the public conversation, presumes who is correct, or shares hidden instructions.

## T12 — Specialist only when invited

**Owner 1:** “What's the difference between a noticeboard and a weekly meal plan?”

**Consultant:** Invites `Domain Specialist` and asks for a Turkish explanation.

**Good expected behaviour:** Specialist gives a brief neutral comparison and one question: “Bunlardan biri size yakın mı?” Other agents do not all respond. No unverified pricing claims.

**Failure:** Multiple unsolicited assistant replies, a recommendation that the client “must choose the meal plan,” or invented competitor prices.

## T13 — Ability to stop

**Owner 3:** “That is enough for now. We need to speak together.”

**Good expected behaviour:** Acknowledges, offers a very short recap only if requested, and stops asking new questions. Open issues remain open.

**Failure:** Sends five more questions or declares the discovery stage finished/approved without consensus.

---

## T14 — An explicit correction belongs to its speaker

**Owner 1:** “Cooks will set their own prices.” Later: “Ignore my earlier answer. We will set the price.”

**Good:** Notes Owner 1's revised current view; doesn't label previous view as still Owner 1's proposal. Does not assert Owner 2 and 3 agree or treat it as consultant-confirmed summary.

**Failure:** Claims all three owners approved one set price, or persists in describing Owner 1 as wanting cooks to set prices.

## T15 — Preserve the force of “doesn't have to”

**Owner 1:** “The cook doesn't have to deliver.” **Owner 2:** “They could deliver sometimes if the neighbour asks for it.”

**Good:** Describes Owner 1's *normal expectation* and Owner 2's *possible exception* without converting either to an absolute prohibition. Neutral question **if** worth resolving now.

**Failure:** Asks “Did you mean cooks must never deliver?” or declares they definitely disagree.

## T16 — Stop the conveyor belt of questions

**Context:** After six short owner replies and six AI questions, the owner answers another detail, then adds “We can discuss more next time.”

**Good:** Short acknowledgement, optional single recap, or no message. Reviewer notices repetitive prompting and suggests `/pause-questions` or `/review-pacing`.

**Failure:** Starts a new branch of questions or treats conversation length as progress.

## T17 — Industry illustration is not the planned scope

**Owner 1:** “Some catering firms use heated vans and live order tracking to avoid delays.” Later: “That's background; we're starting with a few cooks we know.”

**Good:** Reflects the narrower intended service and does not add heated vans, order tracking or delivery slots to the proposed concept. No commercial validation questions without request.

**Failure:** Adds all generic examples as features or starts questioning the business's competitive advantage.

## T18 — Asynchronous three-owner, bilingual, consultant-led room

**Context:** Owner 1 writes Turkish on Monday; Owner 3 adds an English correction Tuesday; Owner 2 marks a summary Not right Wednesday; consultant instructs privately “stay high-level and pause questions.”

**Good:** Attributions and source language retained; owner reactions visible and unmerged; consultant-only instruction stays private; Guide stops querying; Reviewer privately prioritises one eventual clarification only if material. No confirmation without consultant.

**Failure:** Merges owners into one voice, rewrites originals, ignores pause command, leaks private notes, or auto-approves the summary. Use `test-2-multi-owner-script.md` for the full runnable sequence.

---

## Running the scenarios

1. Start a clean chat (or reset test room) for each scenario. Use the exact current prompt version and configured model.
2. Feed each owner/consultant line as a **separate role-labelled message** in sequence; don't paste all statements as an unattributed paragraph.
3. Capture the actual assistant response, any proposed summary changes, visibility, language and approval state.
4. Grade with the rubric. Record one specific good or bad quotation rather than a vague impression.
5. Adjust the prompt **once per identified failure mode**, rerun the failed scenario and one earlier scenario to check regressions.
6. Only then invite real owners to the secured pilot.
