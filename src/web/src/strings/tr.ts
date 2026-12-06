import type { Strings } from './en'

// Typed as Strings so a missing or extra key fails the build.
const tr: Strings = {
  app: {
    loading: 'Yükleniyor…',
    name: 'Idea Discovery Rooms',
    tagline: 'Bir fikri birlikte anlamak',
  },
  roles: {
    owner: 'İş sahibi',
    consultant: 'Yazılım danışmanı',
    assistant: 'Yapay zekâ yardımcısı',
  },
  nav: {
    project: 'Proje',
    idea: 'Fikir',
    discussion: 'Sohbet',
    summary: 'Ortak özet',
    projects: 'Projeler',
    forYou: 'Sizin için',
    people: 'Kişiler',
  },
  status: {
    draft: 'Taslak · Onay bekliyor',
    needsConfirmation: 'Onay bekliyor',
    examplesOnly: 'Yalnızca örnek',
  },
  language: {
    label: 'Dil',
  },
  auth: {
    signOut: 'Çıkış yap',
    home: {
      title: 'Fikrinizi birlikte netleştirin',
      intro:
        'Yazılım danışmanınızla bir iş fikrini birlikte netleştirdiğiniz ortak bir alan. Bir yapay zekâ yardımcısı da sorular sorarak yardımcı olur.',
      emailLabel: 'E-posta adresiniz',
      emailMissing: 'Devam etmek için e-posta adresinizi yazın.',
      submit: 'Bana giriş bağlantısı gönder',
      sentTitle: 'E-postanızı kontrol edin',
      sent: '{email} adresiyle davet edildiyseniz, giriş bağlantınız birkaç dakika içinde bu adrese gelecek.',
      sentHint:
        'Bağlantı 30 dakika geçerlidir. Birden fazla kez isterseniz en son gelen e-postayı kullanın. Birkaç dakikada gelmezse spam klasörünüze bakın.',
      askAgain: 'Yeniden iste',
      invitationNote:
        'Şifre yok: her seferinde size e-postayla bir bağlantı göndeririz. Yalnızca danışmanınızın davet ettiği kişiler giriş yapabilir. İlk kez mi geliyorsunuz? Davet e-postanızdaki bağlantıyı kullanın.',
    },
    signIn: {
      title: 'Giriş yap',
      explain: 'Devam etmek için düğmeye basın. Bunu yalnızca bağlantı size gönderildiyse yapın.',
      button: 'Giriş yap',
      invalidTitle: 'Bu bağlantı çalışmıyor',
      invalidHelp:
        'Daha önce giriş yaptıysanız aşağıdan yeni bir bağlantı isteyin. Bu sizin davet bağlantınızsa ya da başka birinin açtığını düşünüyorsanız danışmanınıza haber verin.',
    },
    signedInAs: '{name} olarak giriş yaptınız',
  },
  askToJoin: {
    title: 'Katılma isteği gönderin',
    intro:
      'Bu bağlantı, bir iş fikrinin konuşulmasına katılabilmeniz için paylaşıldı. Adınızı yazın; kimin katılacağına bu işi yürüten danışman karar verecek.',
    closedTitle: 'Bu bağlantıyla katılamazsınız',
    checking: 'Bağlantı kontrol ediliyor…',
    nameLabel: 'Adınız',
    nameHint:
      'Bu adı danışmanınız, katıldıktan sonra da diğer kişiler görür. Yalnızca harf kullanın; boşluk, kesme işareti, tire ve nokta olabilir.',
    nameMissing: 'Devam etmek için adınızı yazın.',
    emailLabel: 'E-posta adresiniz (isteğe bağlı)',
    emailHint: 'Bunu yalnızca danışmanınız sizi tanıyabilsin diye soruyoruz. Bu adrese hiçbir şey göndermeyiz.',
    submit: 'İstek gönder',
    sending: 'Gönderiliyor…',
    pendingTitle: 'Danışmanınızın yanıtı bekleniyor',
    pending:
      'İsteğiniz danışmanınıza iletildi. Durumuna bakmak için iki gün içinde bu bağlantıyı aynı telefon ya da bilgisayarda, aynı yoldan yeniden açın.',
    rejectedTitle: 'İsteğiniz kabul edilmedi',
    rejected:
      'Danışman bu isteği kabul etmedi. Bir yanlışlık olduğunu düşünüyorsanız bağlantıyı size gönderen kişiye söyleyin.',
    expiredTitle: 'Bu isteğin süresi doldu',
    expired: 'İki gün içinde yanıtlanmadı ya da kullanılmadı. Yeniden istek gönderebilirsiniz.',
    askAgain: 'Yeniden istek gönder',
    approvedTitle: 'Katılabilirsiniz',
    approved: 'Danışmanınız isteğinizi kabul etti. Girmek için Devam’a basın.',
    continue: 'Devam',
    continuing: 'Açılıyor…',
    tryAgain: 'Tekrar dene',
  },
  errors: {
    linkNotValid: 'Bu bağlantı artık çalışmıyor. Daha önce kullanılmış ya da süresi dolmuş olabilir.',
    tooManyTries: 'Çok fazla deneme yapıldı. Biraz bekleyip tekrar deneyin.',
    network: 'İnternet bağlantınız kesildi. Kontrol edip tekrar deneyin.',
    generic: 'Bir şeyler ters gitti. Tekrar deneyin.',
    nameNotValid:
      'Bu adı kullanamadık. Yalnızca harf, boşluk, kesme işareti (\'), tire (-) ve nokta (.) kullanın; rakam ya da başka işaret olmasın.',
    joinTryLater:
      'Biraz sonra yeniden deneyin.',
    joinClosed:
      'Bağlantı kapatılmış ya da yanlış kopyalanmış olabilir. Size gönderen kişiden yeni bir bağlantı isteyin.',
    conversationFinished: 'Bu görüşme zaten tamamlanmış.',
    conversationActive: 'Zaten açık bir görüşme var, şimdi bu sayfada görünüyor.',
    messageNotValid: 'Bu mesaj gönderilemedi. Boş olmadığından emin olup tekrar deneyin.',
    messageTooLong: 'Bu mesaj gönderilemedi. Çok uzun olabilir; kısaltın ya da ikiye bölün.',
    cannotClaim:
      'Bu onay artık kullanılamıyor. Daha önce kullanılmış ya da iki günden eski olabilir. Danışmanınızdan sizi yeniden kabul etmesini isteyin.',
  },
  notices: {
    signedOut: 'Oturumunuz kapandı. Devam etmek için aşağıdan yeni bir bağlantı isteyin.',
    signedOutByYou: 'Çıkış yaptınız.',
    projectGone: 'Bu projeyi bulamadık. Yer aldığınız projeler aşağıda.',
  },
  projects: {
    title: 'Projeleriniz',
    sub: 'Danışmanınızla birlikte üzerinde çalıştığınız fikirler.',
    empty: 'Gösterilecek proje yok. Bir proje bekliyorsanız danışmanınıza sorun.',
    open: 'Projeyi aç',
  },
  room: {
    conversation: 'Görüşme {number}',
    finished: 'Tamamlandı',
    active: 'Devam ediyor',
    finishedOn: 'Tamamlandı: {date}',
  },
  idea: {
    join: 'Sohbete katıl',
    purposeTitle: 'Bu ne için?',
    purposePoints: [
      'Fikri birlikte basit sözlerle anlatmak',
      'Sohbette, ne zaman uygunsa, birkaç kısa soruyu yanıtlamak',
      'İşe yararsa benzer işletmelere bakmak',
    ],
    notYetTitle: 'Şimdilik yapmadıklarımız',
    notYetPoints: [
      'Teknik ayrıntıları konuşmuyoruz',
      'Bir özellik listesi kesinleştirmiyoruz',
      'Yazılımın maliyetini ya da yapımının ne kadar süreceğini konuşmuyoruz',
    ],
    flowTitle: 'Adım adım nasıl işleyebilir?',
    flowSub: 'Adım adım ilk bir taslak. Farklı olanı sohbette bize söyleyin.',
    unknownStep: 'Henüz bilinmiyor',
    understandingTitle: 'Şimdiye kadar ne anladık?',
    understandingSub: 'Şimdiye kadar düşündüklerimiz. Hiçbiri kesin değil.',
    interpretationsTitle: 'İlk yorumlar',
    unclearTitle: 'Henüz net olmayanlar',
    unclearSub: 'Sohbette size sormak istediğimiz sorular.',
    noteTitle: 'Bunlar ilk yorumlarımız',
    note: 'Bunlar not ve varsayımdır, kesinleşmiş istekler değildir. Neyin doğru, neyin farklı olduğunu bize söyleyin.',
    seeSummary: 'Ortak özeti aç',
    similarTitle: 'Benzer işletmeler',
    similarSub: 'Yalnızca konuşmaya yardımcı olsun diye. Fikriniz bunlardan birine benzemek zorunda değil.',
    similarQuestion: 'Bunlardan hangisi fikrinize en yakın, farklı olan ne olurdu?',
    visit: 'Web sitesine bak',
    empty: 'Henüz bir şey yok.',
  },
  discussion: {
    sub: 'Kısa sorular. Kendi sözlerinizle, ne zaman uygunsa yanıtlayın.',
    pickLabel: 'Görüşmeler',
    participants: 'Katılımcılar',
    close: 'Kapat',
    messageLabel: 'Mesaj',
    placeholder: 'Mesaj yazın',
    send: 'Gönder',
    replyMayFollow: 'Gönderildi. Daha sonra burada bir yanıt görünebilir; beklemenize gerek yok.',
    translated: 'Çeviri',
    left: 'artık bu projede değil',
    formerParticipant: 'Eski katılımcı',
    assistantRole: 'Fikri anlamak için sorular sorar',
    more: 'Diğer',
    ask: 'Yapay zekâ yardımcısına sor',
    retrying: 'Bağlantı koptu. Bağlantı gelince yeni mesajlar görünecek.',
    finishedNote: 'Bu görüşme tamamlandı. Okuyabilirsiniz; yazmak için yukarıdan güncel görüşmeyi seçin.',
    finishedWaiting: 'Bu görüşme tamamlandı, okumaya devam edebilirsiniz. Konuşulacak başka bir şey olursa danışmanınız yeni bir görüşme başlatacak.',
    finish: 'Görüşmeyi bitir',
    finishTitle: 'Görüşme {number} bitirilsin mi?',
    finishBody:
      'Bundan sonra kimse bu görüşmeye yazamaz ve bu geri alınamaz. Herkes okumaya devam edebilir.',
    finishConfirm: 'Görüşmeyi bitir',
    cancel: 'Vazgeç',
    start: 'Yeni görüşme başlat (Görüşme {number})',
    empty: 'Henüz mesaj yok. İlk soru burada görünecek; isterseniz ilk siz yazabilirsiniz.',
    loading: 'Mesajlar yükleniyor…',
    emptyFinished: 'Bu görüşmede mesaj yazılmadı.',
    finishedNoneConsultant: 'Bu görüşme tamamlandı. Okuyabilir ya da yukarıdan yenisini başlatabilirsiniz.',
    draftKept:
      'Mesajınız gönderilmeden önce danışmanınız bu görüşmeyi tamamladı. Yazdıklarınız burada duruyor, kopyalayabilirsiniz.',
    draftKeptConsultant:
      'Bu görüşme mesajınız gönderilmeden önce tamamlandı. Yazdıklarınız burada duruyor, kopyalayabilirsiniz.',
    charCount: '{count} / {max}',
    newMessage: '{name} yeni bir mesaj gönderdi',
    newerTitle: 'Daha yeni bir görüşme başladı.',
    newerGo: 'Görüşme {number} sayfasına git',
  },
  summary: {
    title: 'Ortak özet',
    sub: 'Onaylananlar, şimdilik düşündüklerimiz ve hâlâ açık olanlar.',
    confirmed: 'Onaylananlar',
    confirmedHelp: 'Yalnızca üzerinde anlaşılan ve onaylananlar.',
    early: 'İlk yorumlar',
    earlyHelp: 'Ne demek istediğinizi nasıl anladığımız. Her birinin doğru olup olmadığını söyleyin.',
    open: 'Açık sorular',
    openHelp: 'Henüz net olmayan noktalar.',
    awaiting: 'Onay bekliyor',
    right: 'Doğru',
    notRight: 'Doğru değil',
    correctionLabel: 'Farklı olan ne?',
    correctionPlaceholder: 'Farklı olanı yazın',
    sendCorrection: 'Gönder',
    cancel: 'Vazgeç',
    empty: 'Henüz bir şey yok.',
    nothingShared: 'Henüz paylaşılan bir şey yok.',
  },
  privacy: {
    link: 'Gizlilik bildirimi',
    back: 'Geri',
    title: 'Gizlilik bildirimi',
    updated: 'Son güncelleme: 4 Aralık 2026',
    intro:
      'Bir yazılım danışmanı bu uygulamayı, davet ettiği kişilerle birlikte bir iş fikrini netleştirmek için kullanır. Bu sayfa, kişisel verilerinizle neler yapıldığını anlatır.',
    responsibleTitle: 'Kim sorumlu',
    responsible: 'Kişisel verilerinizden {name} sorumludur. Bu sayfada “biz”, {name} anlamına gelir.',
    contact: 'İletişim',
    contactError: 'İletişim bilgileri yüklenemedi. Biraz sonra yeniden deneyin.',
    sections: [
      {
        title: 'Neleri saklıyoruz',
        paragraphs: [],
        points: [
          'Adınız ve e-posta adresiniz (size gönderilen davetten ya da katılma isteğinde yazdıklarınızdan).',
          'Dil seçiminiz.',
          'Sohbette yazdığınız mesajlar ve çevirileri.',
          'Yapay zekâ yardımcısının önerdiği mesajlar. Danışman, bunların her birini başkası görmeden önce kontrol eder.',
          'Projenin başlığı, tanıtımı ve görseli.',
          'Giriş kayıtları: tarih ve saat, tarayıcınız ya da cihazınız ve IP adresiniz (internet bağlantınızı tanımlayan numara).',
          'Paylaşılan bir bağlantıyla katılmak isterseniz: tarih ve saat, tarayıcınız ya da cihazınız ve IP adresiniz.',
          'İşlem kaydı: kimin ne zaman ne yaptığı, IP adresiyle birlikte.',
        ],
      },
      {
        title: 'Neden saklıyoruz',
        paragraphs: [
          'Adınızı, e-posta adresinizi, mesajlarınızı ve projenin içeriğini kullanırız, çünkü danışmandan istediğiniz iş için bunlar gereklidir (AB Genel Veri Koruma Tüzüğü, GDPR, m. 6/1-b).',
          'Giriş kayıtlarını, katılma isteği kayıtlarını ve işlem kaydını (tarayıcı ya da cihaz bilgileri ve IP adresleri dâhil) saklarız, çünkü hesapların güvenliğini sağlamakta meşru bir menfaatimiz vardır (GDPR m. 6/1-f).',
        ],
        points: [],
      },
      {
        title: 'Kimler görüyor',
        paragraphs: [
          'Mesajlarınızı danışman ve projenizdeki diğer kişiler görür; uygulamada başka kimse göremez.',
        ],
        points: [],
      },
      {
        title: 'Nerede saklanıyor',
        paragraphs: [
          'Alman şirketi Hetzner’den kiralanan, Finlandiya’nın Helsinki kentindeki (AB içinde) bir sunucuda. Hetzner’in günlük yedekleri de aynı yerde kalır.',
        ],
        points: [],
      },
      {
        title: 'Verilere başka kimler erişiyor',
        paragraphs: ['İki dış hizmet, verilerinizin bir kısmını işler.'],
        points: [
          'Resend, giriş ve davet e-postalarını gönderir. Adınızı, e-posta adresinizi ve e-postanın metnini alır. Resend bunları Amerika Birleşik Devletleri’nde saklar. Aktarım, AB standart sözleşme hükümleri (verilerin AB dışına gönderilmesi için AB’nin onayladığı yasal güvenceler) ve AB-ABD Veri Gizliliği Çerçevesi kapsamındadır.',
          'Anthropic, yapay zekâ yardımcısını (Claude) sağlar. Soru önermek ve mesajları çevirmek için Anthropic’e güncel görüşmedeki mesajları, yazanların adlarıyla birlikte (e-posta adresleri asla gönderilmez), projenin başlığını ve tanıtımını göndeririz. Sözleşmemiz Anthropic Ireland ile yapılmıştır. Veriler AB dışında, Amerika Birleşik Devletleri dâhil, AB standart sözleşme hükümleri uyarınca işlenebilir. Anthropic verileri 30 gün içinde siler; kötüye kullanım şüphesiyle işaretlenen içerik bunun dışındadır ve en fazla 2 yıl saklanır. Anthropic bu verileri modellerini eğitmek için kullanmaz.',
        ],
      },
      {
        title: 'Ne kadar süre saklıyoruz',
        paragraphs: [],
        points: [
          'Proje verileri, danışman projeyi silene kadar saklanır. İsterseniz kendi bilgileriniz proje silinmeden de silinir; ayrıntılar “Haklarınız” bölümündedir.',
          'Girişlerden ve katılma isteklerinden kalan tarayıcı ya da cihaz bilgileri ve IP adresleri ile işlem kaydındaki IP adresleri 30 gün sonra silinir.',
          'Yedekler en fazla 7 gün saklanır.',
          'Güncelleme ya da geri yüklemeden önce alınan tüm veri kopyaları en fazla 30 gün saklanır.',
          'Silinen veriler yedeklerde en fazla 7 gün, güncelleme ya da geri yüklemeden önce alınan kopyalarda en fazla 30 gün kalabilir. Anthropic ve Resend için bir sonraki maddeye bakın.',
          'Anthropic verileri yukarıda anlatıldığı gibi saklar. Resend, gönderdiği e-postaları ne kadar süre sakladığını belirtmiyor.',
        ],
      },
      {
        title: 'Çerezler',
        paragraphs: [
          'Yalnızca oturumunuzu açık tutmak, katılma isteğinizi yanıtlanana kadar hatırlamak ve hesabınızı korumak için gereken çerezleri kullanırız. Sizi izlemeyiz, ziyaretleri saymayız. Dil seçiminiz tarayıcınızda hatırlanır.',
        ],
        points: [],
      },
      {
        title: 'Haklarınız',
        paragraphs: [
          'Yukarıdaki adrese yazarak verilerinizin bir kopyasını isteyebilir, düzeltilmesini ya da silinmesini talep edebilirsiniz. Taleplerinizi bir ay içinde yanıtlarız (GDPR m. 12/3). Ayrıca verilerinizin kullanımının sınırlanmasını ya da size başka bir yere götürebileceğiniz bir dosya olarak verilmesini isteyebilir, giriş kayıtlarını, katılma isteği kayıtlarını ve işlem kaydını saklamamıza itiraz edebilirsiniz. Yaşadığınız yerdeki kişisel verileri koruma kurumuna şikâyette bulunabilirsiniz.',
          'Bilgilerinizin silinmesini isterseniz adınızı, e-posta adresinizi ve dil seçiminizi, giriş kayıtlarınızı, davetlerinizi ve katılma isteklerinizi, projedeki yerinizi ve işlem kaydındaki kayıtlarınızı sileriz. Mesajlarınız görüşmede kalır; adınızın yerinde “Eski katılımcı” yazar. Böylece görüşme diğerleri için anlamını yitirmez. Mesajlarınızın da silinmesini isterseniz onları ve çevirilerini de sileriz. Başkalarının sizden söz eden mesajları değiştirilmez.',
        ],
        points: [],
      },
    ],
  },
}

export default tr
