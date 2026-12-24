---
name: ui-copy
description: Write or review text that owners see in the app, in English and Turkish, including buttons, labels, hints, empty states, error messages, the language switch and project content on the idea page. Use whenever adding or changing owner-facing text.
---

# Owner-facing text (English and Turkish)

Owners are non-technical. Text must be understood at a glance in either language.

## Both languages
- English is the source. Turkish is written in the same change, never left for
  later. This includes project content: intro, job-flow steps, statements, similar
  businesses. The build refuses a key that exists in only one language.
- English uses British spelling (organise, colour, cancelled).
- Turkish is natural Turkish, not a word-for-word translation, in the polite "siz"
  form, with its own characters: check capital İ and lowercase ı. It is often longer
  than English, so check that it fits at both screen sizes.
- Never show two languages on the same screen, except the language switch and a
  message with its translation beneath.
- The switch says "English" and "Türkçe", or "EN" and "TR" where space is tight. No
  flags.

## Writing
- Plain, everyday words. No technical terms, no abbreviations.
- Buttons: one or two words. Labels: as short as possible.
- Say what happens, not how the system works.
  Good: "Your message was sent." / "Mesajınız gönderildi."
  Not: "Request processed successfully." / "İstek başarıyla işlendi."
- Error messages say what to do next.
  Good: "Connection lost. Check your internet and try again." / "İnternet bağlantınız kesildi. Kontrol edip tekrar deneyin."
- No exclamation marks except in a greeting.
- Do not call the owners' business a "platform", and do not describe it with
  words they have not used.
- Anything unconfirmed says so: "may", "we think", "needs confirmation".

Where text lives: docs/engineering.md §15, and project content in the project's own
data, never in a component.

## Word list
Use these consistently.

| Meaning | English | Turkish | Avoid |
|---|---|---|---|
| Section: the idea | The idea | Fikir | Overview, Proje |
| Section: discussion | Discussion | Sohbet | Chat, Thread, Oturum |
| Section: summary | Shared summary | Ortak özet | Report, Rapor |
| Business owner | Business owner | İş sahibi | Founder, User, Kullanıcı |
| Burak's role | Software consultant | Yazılım danışmanı | Admin, Developer |
| The AI | AI assistant | Yapay zekâ yardımcısı | Bot, Interviewer |
| Confirmed | Confirmed | Onaylandı (heading: Onaylananlar) | Approved, Verified |
| Early interpretation | Early interpretation | Şimdilik anladığımız (heading: Şimdilik anladıklarımız) | Assumption, Varsayım, İlk yorum |
| Open question | Open question | Açık soru | Issue, Sorun |
| Needs confirmation | Needs confirmation | Onay bekliyor | Pending, Beklemede, Teyit bekliyor |
| Owner agrees | Right | Doğru | OK, Approve |
| Owner disagrees | Not right | Doğru değil | Reject, Wrong, Yanlış |
| Translation label | Translated | Çeviri | Auto-translated |
| Send | Send | Gönder | Submit, İlet |
| Your name | Your name | Adınız | Username, Kullanıcı adı |
| Join | Join discussion | Sohbete katıl | Enter, Giriş yap |
| Print version | Print version | Yazdırılabilir sürüm | Download PDF |
| After sending | Sent. A reply may appear here later; there's no need to wait. | Gönderildi. Daha sonra burada bir yanıt görünebilir; beklemenize gerek yok. | A reply will follow (it may not: in Review mode the assistant can rightly stay silent) |

Burak-only screens (the queue, private notes, room settings) are in English
and do not need Turkish.

## When reviewing
List each string that breaks a rule, with a suggested replacement in both
languages. Flag any key missing from either file and any screen that mixes
languages.
