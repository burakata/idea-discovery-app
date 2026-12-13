// Text that exists only in the demo: the prototype's own controls and the
// simulated sign-in. Kept apart from en.ts and tr.ts so the api build leaves it
// out. Typed so a missing or extra key in either language fails the build.
import type { Lang } from '../languages'
import { useT } from './index'

const en = {
  preview: {
    label: 'Interactive preview',
    short: 'Preview',
    explain: 'The assistant and sharing are simulated. Everything stays in this browser.',
    viewAs: 'View as',
    reset: 'Reset demo',
  },
  // The scripted assistant in the discussion, and what it simulates.
  discussion: {
    scripted: 'Scripted example',
    simulatedTitle: 'Replies here are examples',
    simulatedBody:
      'The assistant’s replies are scripted, not written by AI. Messages stay in this browser and are not shared.',
  },
  sample: {
    tag: 'Demo',
    tryTitle: 'Just looking around?',
    tryExplain: 'Open the demo as the sample consultant. Everything is invented and stays in this browser.',
    tryButton: 'Try the demo',
    noEmail: 'This is the demo: no email is sent, whatever you write here.',
    code: 'No email is sent in the demo. Enter {code} to try signing in as the sample consultant.',
    notifySimulated: 'Demo only: no email is sent.',
    linkTitle: 'Sample sign-in link',
    linkExplain: 'In the real app this page opens from the emailed link. Here it is only a sample.',
    joinNote:
      'This is the demo: your request stays in this browser. To answer it, switch to the sample consultant under View as, or sign in as the consultant on the home page.',
  },
  privacy: {
    note: 'The name and email address below are examples. In the demo, nothing you type leaves your browser and no AI is used. The notice below describes the real app.',
  },
}

export type DemoStrings = typeof en

const tr: DemoStrings = {
  preview: {
    label: 'Etkileşimli önizleme',
    short: 'Önizleme',
    explain:
      'Yapay zekâ yardımcısı ve paylaşım gerçek değil, yalnızca nasıl çalışacağını gösterir. Her şey bu tarayıcıda kalır.',
    viewAs: 'Kimin gözünden',
    reset: 'Demoyu sıfırla',
  },
  discussion: {
    scripted: 'Örnek yanıt',
    simulatedTitle: 'Buradaki yanıtlar örnektir',
    simulatedBody:
      'Yardımcının yanıtları önceden yazılmıştır, yapay zekâ yazmıyor. Mesajlar bu tarayıcıda kalır, kimseyle paylaşılmaz.',
  },
  sample: {
    tag: 'Demo',
    tryTitle: 'Sadece göz atıyor musunuz?',
    tryExplain: 'Demoyu örnek danışman olarak açın. Tüm bilgiler örnektir ve bu tarayıcıda kalır.',
    tryButton: 'Demoyu dene',
    noEmail: 'Burası demo: buraya ne yazarsanız yazın e-posta gönderilmez.',
    code: 'Demoda e-posta gönderilmez. Örnek danışman olarak giriş yapmak için {code} kodunu yazın.',
    notifySimulated: 'Yalnızca demo: e-posta gönderilmez.',
    linkTitle: 'Örnek giriş bağlantısı',
    linkExplain: 'Gerçek uygulamada bu sayfa e-postadaki bağlantıdan açılır. Burada yalnızca bir örnektir.',
    joinNote:
      'Burası demo: isteğiniz bu tarayıcıda kalır. Yanıtlamak için Kimin gözünden bölümünden örnek danışmana geçin ya da ana sayfadan danışman olarak girin.',
  },
  privacy: {
    note: 'Aşağıdaki ad ve e-posta adresi örnektir. Demoda yazdıklarınız tarayıcınızdan çıkmaz ve yapay zekâ kullanılmaz. Aşağıdaki bildirim gerçek uygulamayı anlatır.',
  },
}

const demoStrings: Record<Lang, DemoStrings> = { en, tr }

// English only: Burak's demo screens.
export const demoConsultant = {
  scriptDone: 'The scripted replies have run out. Use Reset demo to start again.',
  scripted: 'Scripted example',
  noteSample: 'Sample note',
  noteSimulated:
    'This note is a hand-written sample. In the real app the assistant writes a new one when you ask.',
  // The queue's summary and job-flow proposals, and the automatic switch, are demo-only
  // until the real assistant proposes them (a later milestone).
  queue: {
    // The AI mode is chosen in the discussion, as in the real app; only the replies are scripted.
    modeNote:
      'In the demo the assistant’s replies are scripted, whichever AI mode you choose. Summary suggestions and job-flow changes are samples.',
    // Said under the summary suggestions, so a sample is never taken for the assistant's reading.
    proposalNote: 'These suggestions are scripted samples: nobody read the discussion.',
    // Said on every specialist answer, so a sample is never taken for a reading.
    specialistNote:
      'Simulated: the demo does not read the discussion. This answer is a sample built from its messages.',
    // What a simulated specialist run says. Generic on purpose: nobody read the discussion.
    specialistSample: {
      // The reason the simulated assistant gives for its private consult.
      consultReason: 'Simulated: the assistant asks the reviewer whether the latest owner answer is clear.',
      finding: 'Sample finding: the newest owner message is where a real review would look first.',
      point: 'Sample line: a real review would say here what this message shows.',
      why: 'Sample reason: a real review would say why this matters for the discussion.',
      empty: 'Sample finding: no owner has written yet, so there is nothing to review.',
      explanation:
        'Sample background on “{topic}”: a real answer would give a few plain sentences of general background here.',
      question: {
        en: 'Could you say a little more about how that works today?',
        tr: 'Bunun bugün nasıl işlediğini biraz daha anlatır mısınız?',
      },
    },
    // What a simulated draft says. Generic on purpose: nobody read the discussion.
    editorSample: {
      snapshot: {
        en: 'Sample snapshot: a real draft would say in a few plain sentences what the owners have said so far.',
        tr: 'Örnek özet: gerçek bir taslak, iş sahiplerinin şimdiye kadar söylediklerini birkaç sade cümleyle anlatır.',
      },
      topic: { en: 'Sample topic for next time', tr: 'Bir sonraki görüşme için örnek konu' },
      question: {
        en: 'Could you tell us about one ordinary example from start to end?',
        tr: 'Baştan sona sıradan bir örnek anlatabilir misiniz?',
      },
      step: {
        who: { en: 'Sample person', tr: 'Örnek kişi' },
        what: {
          en: 'Sample step: a real draft would say who does what.',
          tr: 'Örnek adım: gerçek bir taslak, kimin ne yaptığını söyler.',
        },
        unknown: false,
        icon: 'people' as const,
      },
      card: {
        label: { en: 'Sample way of working', tr: 'Örnek çalışma biçimi' },
        how: {
          en: 'Sample card: a real draft would describe how similar businesses work.',
          tr: 'Örnek kart: gerçek bir taslak, benzer işletmelerin nasıl çalıştığını anlatır.',
        },
      },
      point: 'Sample line: a real draft would say here what this message says.',
      inferred: 'Sample inference: a real draft would list its own reading here.',
      open: 'Sample open point: a real draft would list what is still unknown here.',
    },
    jobFlowChange: 'Job-flow change',
    restsOn: 'Rests on',
    now: 'Now',
    proposed: 'Proposed',
    who: 'Who',
    what: 'What happens',
    save: 'Save',
  },
}

// Burak's Edit project screen in the demo.
export const demoProjectForm = {
  imageNote: 'This is the demo: the image stays in this browser, and it can be up to 1 MB.',
}

// Burak's people screen in the demo: what it simulates, in plain words.
export const demoPeople = {
  note: 'This is the demo: no email is sent, the links are samples that open nothing, and the sign-ins are invented.',
  sampleLink: 'This is a sample link: it opens nothing and signs nobody in.',
  joinLink: 'This is a sample link: it opens the demo’s ask-to-join page in this browser only.',
}

export function useDemoT(): DemoStrings {
  return demoStrings[useT().lang]
}
