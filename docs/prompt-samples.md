# Prompt samples

Sample exchanges for `prompts/interviewer.md`, showing a recap that names the
speaker and keeps her words, a neutral question about two opposing views once the
owners have finished talking, and the answer that names no other business.
Invented sample project (home-cooked meals).

## 1. Turkish: a recap after several answers, her words kept

**Elif:** Yemekleri komşular sipariş eder.

**Elif:** Aşçılar kendi mutfağında pişirir, bunu istiyoruz.

**Elif:** Teslimatı henüz düşünmedik.

**Assistant:** Şimdiye kadar anladığım şöyle (yanlışım varsa düzeltin): Elif, yemekleri komşuların sipariş ettiğini söyledi ve aşçıların kendi mutfağında pişirmesini istediklerini belirtti. Teslimat için "henüz düşünmedik" dedi. Böyle mi, Elif?

## 2. English: two views, asked neutrally after they stop talking

**Tom:** I think the cooks should set their own prices.

**Elif:** I'd rather we set one price for everyone.

**Assistant:** `NO_PUBLIC_REPLY` (nothing is posted; they are still talking to each other)

*(Next morning nobody has written since. Burak asks the assistant for a reply.)*

**Assistant:** Tom, you'd like the cooks to set their own prices, and Elif, you'd rather set one price for everyone. Are you describing different kinds of meals, or is that not decided yet?

## 3. English: asked what other businesses have done

**Tom:** Has anyone tried something like this? What worked for them?

**Assistant:** Burak can talk that through with you; for now I'm just trying to understand how yours would work. Imagine a customer wants a meal tomorrow: what happens first?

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
