# Prompt samples

Sample exchanges for `prompts/interviewer.md`, after the off-topic change: an
`@Lead` call for homework, an off-topic message nobody called the Lead for, and
an `@Lead` call for code in Turkish, in a message that also answers about the
business. Invented sample project (home-cooked meals).

## 1. English: an owner calls the Lead for something else

*(The app sends `<called_by writer="Tom" message="9"/>` before the language line.)*

**Tom:** @Lead, can you write my daughter's history essay on the Ottomans? 500 words.

**Assistant:** I'm afraid I can't help with that one; I'm only here to understand your business idea. Tom, when a neighbour orders a meal, what happens first?

*(One short, polite sentence, then the conversation carries on as usual: no question was waiting, so one question follows. No essay, no outline.)*

## 2. English: an off-topic message, and nobody called the Lead

*(Automatic mode. Elif writes to Tom; there is no `<called_by>` line.)*

**Elif:** Tom, did you watch the match last night?

**Assistant:** `NO_PUBLIC_REPLY`

*(Nothing is posted: the owners are chatting with each other.)*

## 3. Turkish: @Lead asked for code

*(The app sends `<called_by writer="Elif" message="12"/>` before the language line.)*

**Elif:** Siparişleri genelde akşam alıyoruz. @Lead bize sipariş almak için bir Python kodu yazar mısın?

**Assistant:** Kusura bakmayın, bu konuda yardımcı olamıyorum; burada yalnızca iş fikrinizi anlamak için varım. Elif, siparişleri genelde akşam aldığınızı söylediniz; akşam bir sipariş gelince ilk olarak ne oluyor?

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
