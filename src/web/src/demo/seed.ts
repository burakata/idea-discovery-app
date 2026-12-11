// Invented demo data for the home-cooked meals room. None of it was said by
// real people. Project content lives in projects/homeMeals.ts, not here.
import type { NextGuideContent } from '../state/context'
import type { DemoAgentRun, Message, QueueItem, Reaction, Statement, StatementProposal } from '../state/types'
import type { Bilingual } from '../projects/types'
import { buildQuestionOptions } from '../state/questionRules'
import { opening, seededLine } from './script'

export interface RoomSeed {
  messages: Message[]
  reactions: Record<string, Reaction[]>
  // What the sample says about where some statements came from, who said them and how they were
  // reworded; a statement not listed came from the discussion, in its first wording.
  statements: Record<
    string,
    Partial<Pick<Statement, 'text' | 'source' | 'conversationNumber' | 'saidBy' | 'version' | 'earlier' | 'sources'>>
  >
  // Starting statements shown as already confirmed. Empty in the demo.
  confirmed: string[]
  queue: QueueItem[]
  // What the demo's simulated "Suggest summary changes" finds next (see Room.suggestions).
  suggestions: StatementProposal[]
  // Simulated specialist runs already finished, so the screens are not empty.
  agentRuns?: DemoAgentRun[]
  scriptIndex: number
  // What Burak chose for a conversation: owners see the topic, he sees the questions too.
  guide?: NextGuideContent
  // Scripted lines that are offered with options, by their place in the script.
  lineOptions?: Record<number, Bilingual[]>
}

export interface SampleNote {
  written: string
  sections: { heading: string; caveat?: string; items: string[] }[]
}

const whoUsesIt = seededLine(0)
const firstStep = seededLine(1)
const whatNext = seededLine(2)

export const homeMealsSeed: RoomSeed = {
  messages: [
    {
      id: 'seed-1',
      authorId: 'assistant',
      at: '2026-11-12T09:10:00',
      lang: 'en',
      text: opening.en,
      translation: opening.tr,
      scripted: true,
    },
    {
      id: 'seed-2',
      authorId: 'elif',
      at: '2026-11-12T09:42:00',
      lang: 'tr',
      text: 'Merhaba. Kısaca şöyle: evde yemek yapan insanların yemeklerini komşularına satabilmesini istiyoruz.',
      translation:
        'Hello. In short: we would like people who cook at home to be able to sell their meals to their neighbours.',
    },
    {
      id: 'seed-3',
      authorId: 'assistant',
      at: '2026-11-12T10:05:00',
      lang: 'tr',
      text: whoUsesIt.tr,
      translation: whoUsesIt.en,
      scripted: true,
      options: buildQuestionOptions('seed-3', [
        { en: 'People who live nearby', tr: 'Yakında oturanlar' },
        { en: 'People from anywhere in town', tr: 'Şehrin her yerinden insanlar' },
      ]),
    },
    {
      id: 'seed-4',
      authorId: 'elif',
      at: '2026-11-12T10:31:00',
      lang: 'tr',
      answersOption: 'seed-3-o1',
      text: 'Yakında oturanlar\nBence en çok yakında oturan, akşam yemek yapmaya vakti olmayan insanlar.',
      translation: 'People who live nearby\nI think mostly people who live nearby and have no time to cook in the evening.',
    },
    {
      id: 'seed-5',
      authorId: 'tom',
      at: '2026-11-12T13:15:00',
      lang: 'en',
      text: 'Agreed. I’d add that the cook decides what to make each day. We shouldn’t tell anyone what to cook.',
      translation:
        'Katılıyorum. Şunu da ekleyeyim: ne pişireceğine her gün yemek yapan kişi karar verir. Kimseye ne pişireceğini söylemememiz gerekir.',
    },
    {
      id: 'seed-6',
      authorId: 'elif',
      at: '2026-11-12T13:40:00',
      lang: 'tr',
      text: 'Evet, herkes kendi menüsünü kendisi belirlesin.',
      translation: 'Yes, let everyone set their own menu.',
    },
    {
      id: 'seed-7',
      authorId: 'assistant',
      at: '2026-11-12T14:02:00',
      lang: 'tr',
      text: firstStep.tr,
      translation: firstStep.en,
      scripted: true,
    },
    {
      id: 'seed-8',
      authorId: 'burak',
      at: '2026-11-13T09:05:00',
      lang: 'en',
      text: 'Thank you both. Hasan, when you join, I’d like to hear your first thoughts too.',
      translation: 'İkinize de teşekkürler. Hasan, katıldığınızda sizin ilk düşüncelerinizi de duymak isterim.',
    },
    {
      id: 'seed-9',
      authorId: 'elif',
      at: '2026-11-13T11:48:00',
      lang: 'tr',
      text: 'Bence yemekler bir gün önceden sipariş edilmeli, böylece kimse boşuna yemek pişirmez.',
      translation: 'I think meals should be ordered a day ahead, so nobody cooks food for nothing.',
    },
    // Tom answers the assistant's question last, so the queued reply follows his message.
    {
      id: 'seed-10',
      authorId: 'tom',
      at: '2026-11-13T14:20:00',
      lang: 'en',
      text: 'Back to the earlier question: a neighbour sees what is on offer and asks the cook for a portion. Then they agree a time to collect it.',
      translation:
        'Önceki soruya dönersem: komşu neler olduğunu görüyor ve yemek yapandan bir porsiyon istiyor. Sonra yemeğin alınacağı saati birlikte kararlaştırıyorlar.',
    },
  ],
  reactions: {
    'neighbours-buy': [
      { personId: 'elif', kind: 'right', version: 1 },
      { personId: 'tom', kind: 'right', version: 1 },
    ],
    'nearby-customers': [{ personId: 'elif', kind: 'right', version: 1 }],
    'cook-chooses': [
      { personId: 'elif', kind: 'right', version: 1 },
      { personId: 'tom', kind: 'right', version: 1 },
    ],
    'order-ahead': [
      { personId: 'elif', kind: 'right', version: 1 },
      {
        personId: 'tom',
        kind: 'notRight',
        version: 1,
        correction: {
          lang: 'en',
          text: 'Not always a day ahead. Some cooks make extra and sell what is left.',
          translation: 'Her zaman bir gün önceden değil. Bazı yemek yapanlar fazladan pişirip kalanı satar.',
        },
      },
    ],
  },
  statements: {
    // Said by Tom in the discussion.
    'cook-chooses': { saidBy: ['tom'], sources: ['seed-5'] },
    'neighbours-buy': { sources: ['seed-2'] },
    // Burak reworded it after Elif marked it right: her answer shows the earlier words.
    'nearby-customers': {
      text: {
        en: 'Customers are mostly people who live close to the cook.',
        tr: 'Müşteriler çoğunlukla yemek yapan kişiye yakın oturan insanlar.',
      },
      version: 2,
      sources: ['seed-4'],
      earlier: {
        1: { en: 'Customers are mostly people who live nearby.', tr: 'Müşteriler çoğunlukla yakında oturan insanlar.' },
      },
    },
    // Burak added it after meeting the owners.
    'start-small': { source: 'inPerson' },
  },
  // Nothing starts as confirmed. Hasan has not joined, and only Burak confirms.
  confirmed: [],
  queue: [
    // The reply to Tom's message, the last in the thread.
    {
      id: 'seed-q1',
      kind: 'message',
      replyTo: 'tom',
      lang: 'en',
      text: whatNext.en,
      translation: whatNext.tr,
    },
    // The owners disagree, so it replaces the early interpretation with an open question
    // holding both views.
    {
      id: 'seed-q4',
      kind: 'statement',
      group: 'open',
      replaces: 'order-ahead',
      text: {
        en: 'Are meals always ordered a day ahead? Elif thinks they should be, so nobody cooks food for nothing.',
        tr: 'Yemekler her zaman bir gün önceden mi sipariş ediliyor? Elif öyle olması gerektiğini düşünüyor, böylece kimse boşuna yemek pişirmez.',
      },
      // It claims only what Elif's message says; Tom's disagreement stays visible as his answer on the statement.
      messageIds: ['seed-9'],
      readVersion: 1,
    },
    // Records Tom's view of the handover. The step stays a question, because Elif has
    // not said how it works and Hasan has not joined.
    {
      id: 'seed-q3',
      kind: 'jobFlow',
      stepId: 'handover',
      who: {
        en: 'How does the meal reach the neighbour, and how do they pay?',
        tr: 'Yemek komşuya nasıl ulaşıyor, ödeme nasıl yapılıyor?',
      },
      what: {
        en: 'Tom says they agree a time and the neighbour collects it. Elif and Hasan have not said yet.',
        tr: 'Tom’a göre bir saat kararlaştırılıyor ve komşu yemeği gidip alıyor. Elif ve Hasan henüz bir şey söylemedi.',
      },
      unknown: true,
      source: { saidBy: 'tom', quote: 'agree a time to collect it' },
    },
  ],
  // Found by the simulated run once the first suggestion has been dealt with or closed. It says no
  // more than Tom's message: how a neighbour asks, not how the meal is collected or paid for.
  suggestions: [
    {
      id: 'seed-q5',
      kind: 'statement',
      group: 'early',
      replaces: 'how-ordered',
      text: {
        en: 'A neighbour sees what is on offer and asks the cook for a portion.',
        tr: 'Komşu nelerin sunulduğunu görür ve yemek yapandan bir porsiyon ister.',
      },
      messageIds: ['seed-10'],
      readVersion: 1,
    },
  ],
  // One finished review, so the specialists' screens are not empty. It claims only what message 9 says
  // and what Tom's answer on the summary says; the demo labels it as simulated.
  agentRuns: [
    {
      id: 'seed-ar1',
      role: 'clarity_reviewer',
      purpose: null,
      conversationNumber: 1,
      state: 'done',
      failureReason: null,
      readUpTo: 10,
      createdAt: '2026-11-13T15:00:00.000Z',
      updatedAt: '2026-11-13T15:00:20.000Z',
      result: {
        role: 'clarity_reviewer',
        finding:
          'Elif says meals should be ordered a day ahead. Tom answered “Not right” on that line of the summary and added a correction.',
        evidence: [{ message: 9, point: 'Elif says meals should be ordered a day ahead, so nobody cooks food for nothing.' }],
        ambiguity: {
          kind: 'disagreement',
          text: 'Tom’s correction says some cooks make extra and sell what is left, so ordering ahead may not always apply.',
        },
        interviewerIssue: null,
        nextAction: {
          kind: 'question',
          text: 'Does a meal always have to be ordered a day ahead, or can it also be bought on the day?',
          language: 'en',
          when: 'now',
        },
        why: 'Two owners gave different answers on this point, and the summary shows it only as an open question.',
        caution: null,
      },
    },
  ],
  scriptIndex: 3,
  guide: {
    conversationNumber: 1,
    topic: { en: 'One order, from start to finish', tr: 'Bir siparişin baştan sona yolu' },
    questions: [
      { en: 'How does a neighbour ask for a meal?', tr: 'Bir komşu yemeği nasıl istiyor?' },
      { en: 'What happens when the meal is ready?', tr: 'Yemek hazır olunca ne oluyor?' },
    ],
  },
  // "How would the business make money?"
  lineOptions: {
    3: [
      { en: 'Customers pay extra', tr: 'Müşteriler fazladan öder' },
      { en: 'Cooks pay', tr: 'Yemek yapanlar öder' },
    ],
  },
}

// A sample of what prompts/consultant-notes.md asks the assistant to write.
export const homeMealsNote: SampleNote = {
  written: '2026-11-13T15:00:00',
  sections: [
    {
      heading: 'What is confirmed',
      items: ['Nothing yet. No statement has been confirmed, and Hasan has not joined.'],
    },
    {
      heading: 'What is still interpretation',
      items: [
        'People who cook at home sell meals to their neighbours. Elif and Tom both marked it right.',
        'Each cook decides what to make. Elif and Tom both marked it right.',
        'Customers may mostly live nearby. Elif marked it right; Tom has not reacted.',
        'A few portions at a time, and starting with a few known cooks: nobody has reacted yet.',
      ],
    },
    {
      heading: 'Where the owners disagree',
      items: [
        'Ordering a day ahead. Elif marked it right and gave the reason that nobody cooks food for nothing. Tom marked it not right: some cooks make extra and sell what is left. The two may not conflict.',
      ],
    },
    {
      heading: 'What I would ask next',
      items: [
        'Does the neighbour always collect the meal, or does it sometimes come to them? So far only Tom has described it, and only the collecting.',
        'What happens if a cook cannot make a meal they offered?',
        'Who sets the price of a meal?',
        'How does the neighbour pay?',
        'Hasan, how do you see ordering ahead compared with selling what is left?',
      ],
    },
    {
      heading: 'What this may mean for the software',
      caveat: 'My reading, not the owners’ words.',
      items: [
        'Tom describes neighbours asking cooks directly, so each cook may need a simple way to say what is on offer today.',
        'Some meals are made to order and some are made extra, so an offer may need to say which kind it is.',
      ],
    },
  ],
}

export const seeds: Record<string, RoomSeed | undefined> = { 'home-meals': homeMealsSeed }
export const sampleNotes: Record<string, SampleNote | undefined> = { 'home-meals': homeMealsNote }

// The demo opens as Burak, on the list of projects.
export const startingViewer = 'burak'
