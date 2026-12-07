# Prompt samples

Sample exchanges for `prompts/interviewer.md`, after the AI-modes change: an
`@Lead` call, an owner asking whether Burak checks the assistant, and an `@Lead`
while a question is still waiting. Invented sample project (home-cooked meals).

## 1. English: an owner calls the Lead with @Lead

*(The app sends `<called_by writer="Elif" message="6"/>` before the language line.)*

**Elif:** @Lead, can you sum up where we are?

**Assistant:** Elif, here is my understanding so far (please correct me): neighbours would order meals, and cooks would prepare them in their own kitchens. Delivery is not decided yet. Is that right?

## 2. Turkish: an owner asks whether Burak checks the assistant

**Tom:** Burak bu yazdıklarınızı kontrol ediyor mu?

**Assistant:** Evet, Burak bu sohbeti okuyor ve gerektiğinde araya girebilir. Peki Tom, bir siparişin nasıl başladığını örnekle anlatır mısınız?

*(Never "Burak approves what I write" or "before it is posted": in Automatic mode it is posted as written.)*

## 3. English: @Lead while a question is still waiting

*(Burak asked Elif "Who does the cooking on a busy night?" and she has not answered.)*

**Tom:** @Lead, what do you think we should do about delivery?

**Assistant:** Tom, that's not for me to judge; I'm here to understand it as you see it. Elif, Burak asked who does the cooking on a busy night, when you have a moment.

# Translation samples

Sample translations for `prompts/translate.md` (shown beneath a message, with no
approval). They show a statement's strength kept exactly, a hedge kept, and a
message that is already in the target language. Same invented project.

## 4. Turkish to English: "does not have to" stays "does not have to"

**Elif:** Aşçı yemeği kendisi getirmek zorunda değil, isterse kurye de gelebilir.

**Translation (en):** The cook does not have to bring the meal themselves; if they'd rather, a courier can come instead.

## 5. English to Turkish: the hedge is kept

**Tom:** I think most orders would probably come in the evening, but we're not sure yet.

**Translation (tr):** Sanırım siparişlerin çoğu muhtemelen akşamları gelir ama henüz emin değiliz.

## 6. Already in the target language

**Elif** (her language setting is English, but she wrote in Turkish): Fiyatı aşçılar belirlesin.

**Asked for:** `tr` · **Returned:** `SAME_LANGUAGE`. The message is relabelled Turkish, and an English translation is made instead: "Let the cooks set the price."
