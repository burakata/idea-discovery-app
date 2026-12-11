# Prompt samples

Sample exchanges for `prompts/interviewer.md`, after the multiple-choice
change: options for alternatives the owners raised, a bare "Something else",
and a question that stays open. Invented sample project (home-cooked meals).

## 1. English: the owners raised both alternatives

**Tom:** Some neighbours would collect the meal, others want it brought to them. For one order it's one or the other.

**Assistant:** Tom, for one order, which of these happens?
`<options>`
`- en: The neighbour collects it | tr: Komşu gelip alır`
`- en: It is brought to the neighbour | tr: Komşuya götürülür`
`</options>`

*(The app shows both, then "Something else" and "Not decided".)*

## 2. English: "Something else" with no note

**Elif** taps "Something else": Something else

**Assistant:** Elif, what did you have in mind?

*(Asked once. If she says nothing, it is not asked again.)*

## 3. Turkish: more than one answer can hold, so no options

**Elif:** Hem komşular hem de yakındaki dükkânlarda çalışanlar sipariş verebilir.

**Assistant:** Elif, komşuların ve dükkân çalışanlarının sipariş verebileceğini söylediniz. Böyle bir sipariş ilk olarak nasıl başlıyor?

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
