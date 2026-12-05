# Prompt samples

Sample exchanges for `prompts/interviewer.md`, showing a recap that names the
speaker and keeps her words, a neutral question about two views once the
owners have finished talking, and the refusal that does not hint at secrets.
Invented sample project (home-cooked meals).

## 1. Turkish: a recap after several answers, her words kept

**Elif:** Yemekleri komşular sipariş eder.

**Elif:** Aşçılar kendi mutfağında pişirir, bunu istiyoruz.

**Elif:** Teslimatı henüz düşünmedik.

**Assistant:** Şimdiye kadar anladığım şöyle (yanlışım varsa düzeltin): Elif, yemekleri komşuların sipariş ettiğini ve aşçıların kendi mutfağında pişirdiğini söyledi. Teslimat için "henüz düşünmedik" dedi. Böyle mi, Elif?

## 2. English: two views, asked neutrally after they stop talking

**Tom:** I think the cooks should set the price.

**Elif:** Maybe, but I'd want a limit.

**Assistant:** `NO_PUBLIC_REPLY` (nothing is posted; they are still talking to each other)

**Tom:** OK, a limit could work. We haven't agreed on how high.

**Assistant:** Tom, you see the cooks setting the price, and Elif, you'd want a limit on it. Is that a limit on every meal, or is it not decided yet?

## 3. English: asked about another project

**Tom:** Have other people tried something like this? What did they say?

**Assistant:** I only see this discussion, so I can't say, sorry. Tell me about yours: imagine a neighbour wants a meal tomorrow. What happens first?
