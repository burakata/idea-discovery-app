// Owner-facing text. English is the source; every key must also exist in tr.ts.

// One block of the privacy notice: a title, then paragraphs and bullet points (either may be empty).
export interface PrivacySection {
  title: string
  paragraphs: string[]
  points: string[]
}

const en = {
  app: {
    loading: 'Loading…',
    tryAgain: 'Try again',
    name: 'Idea Discovery Rooms',
    tagline: 'Understanding an idea together',
  },
  roles: {
    owner: 'Business owner',
    consultant: 'Software consultant',
    assistant: 'AI assistant',
  },
  nav: {
    project: 'Project',
    idea: 'The idea',
    discussion: 'Discussion',
    summary: 'Shared summary',
    projects: 'Projects',
    // Burak's own links inside a room.
    manage: 'Manage',
    people: 'People',
  },
  status: {
    draft: 'Draft · Needs confirmation',
    needsConfirmation: 'Needs confirmation',
    examplesOnly: 'Examples only',
  },
  language: {
    label: 'Language',
  },
  // The switch for the emails that say something is waiting (decisions, 2026-12-10).
  notifications: {
    label: 'Email me when something is waiting for me',
  },
  auth: {
    signOut: 'Sign out',
    // The phone header's menu button.
    account: 'Account',
    home: {
      access: 'By invitation only',
      title: 'Talk through your business idea.',
      intro: 'Answer short questions in your own words. Your consultant and an AI assistant help you turn those answers into a shared summary you can check.',
      how: 'How it works',
      firstVisit: 'First visit? Open the personal link in your invitation. You won’t need a password.',
      example: 'Example conversation',
      question: 'Think of the last order you received. How did it come in?',
      you: 'You',
      answer: 'A neighbour sent me a message on Friday asking for two loaves.',
      audience: 'Your replies are visible to everyone in your project.',
      steps: [
        { title: 'Reply in your own time', detail: 'Write in English or Turkish whenever you have a moment.' },
        { title: 'Check the summary', detail: 'Point out anything we misunderstood and tell us what to change.' },
        { title: 'Agree on the details', detail: 'Your consultant confirms the points you agree on.' },
      ],
      back: 'Back to welcome page',
      emailLabel: 'Your email address',
      emailMissing: 'Write your email address to continue.',
      emailInvalid: 'Check your email address. It should look like name@example.com.',
      submit: 'Send email',
      sentTitle: 'Check your email',
      sent: 'If you have an account for {email}, look for our email. Open the link within 30 minutes or enter the code here.',
      codeLabel: 'Six-digit code',
      codeHint: 'The code lasts 10 minutes. You have five tries. Use the newest email.',
      codeFormat: 'Enter all six digits from the email.',
      codeError: 'That code did not work. Check the newest email or ask for a new one.',
      sentHint:
        'No email? Check the address and your spam folder. After several requests, wait an hour or contact your consultant.',
      askAgain: 'Resend email',
      countdown: 'Resend in {seconds}s',
      changeEmail: 'Change address',
      backToCode: 'Enter code',
      invitationNote:
        'First time here? Open the personal link in your consultant’s invitation. Returning? Request a sign-in email.',
    },
    signIn: {
      title: 'Sign in',
      explain: 'Press the button to continue. Only do this if the link was sent to you.',
      button: 'Sign in',
      welcome: 'Welcome back, {name}',
      alreadyIn: 'You’re already signed in on this device. You can continue without using the link.',
      continue: 'Continue',
      switchHelp: 'Was the link sent to another account of yours? Use it to switch accounts on this device.',
      switch: 'Switch accounts',
      keepSession: 'This link is no longer available. You’re still signed in. To switch accounts, ask for a new email below.',
      invalidTitle: 'This link does not work',
      invalidHelp:
        'If you have signed in before, ask for a new link below. If this was your invitation, or you think someone else opened it, tell your consultant.',
    },
    signedInAs: 'Signed in as {name}',
    bookmark: 'To come back, bookmark this project in your browser. The sign-in email works only once.',
    projectLink: 'Project address',
    dismiss: 'Got it',
  },
  // Asking to join a project: the page behind a project link. It says nothing of the project.
  askToJoin: {
    title: 'Ask to join',
    intro:
      'Someone shared this link so you can take part in talking through a business idea. Write your name and the consultant running it will decide whether to let you in.',
    closedTitle: 'This link cannot be used to join',
    checking: 'Checking the link…',
    nameLabel: 'Your name',
    nameHint:
      'Your consultant sees this name, and so do the others once you join. Use letters only; spaces, apostrophes, hyphens and full stops are fine.',
    nameMissing: 'Write your name to continue.',
    emailLabel: 'Your email address (optional)',
    emailHint: 'We ask only so your consultant can recognise you. We will not send anything to it.',
    submit: 'Ask to join',
    sending: 'Sending…',
    pendingTitle: 'Waiting for your consultant’s answer',
    pending:
      'Your request has been sent to your consultant. To check on it, open this same link again the same way on this phone or computer, within two days.',
    rejectedTitle: 'Your request was not accepted',
    rejected:
      'The consultant did not accept this request. If you think this is a mistake, tell the person who sent you the link.',
    expiredTitle: 'This request has expired',
    expired: 'It was not answered, or not used, within two days. You can ask again.',
    askAgain: 'Ask again',
    approvedTitle: 'You can join',
    approved: 'Your consultant accepted your request. Press Continue to go in.',
    continue: 'Continue',
    continuing: 'Opening…',
    claimDeadTitle: 'Ask your consultant',
  },
  // Shown when the app opens and cannot reach the server.
  connect: {
    title: 'We could not connect',
    help: 'Check your internet connection and try again. If it still does not work, try again a little later. If it keeps happening, tell your consultant.',
  },
  errors: {
    linkNotValid: 'This link no longer works. It may have been used already or be too old.',
    tooManyTries: 'Too many tries. Wait up to an hour, then try again.',
    network: 'Connection lost. Check your internet and try again.',
    generic: 'Something went wrong. Try again.',
    languageNotSaved: 'Your language choice was not saved. Press EN or TR again when your internet is back.',
    nameNotValid:
      'We could not use that name. Use only letters, spaces, apostrophes (\'), hyphens (-) and full stops (.), with no numbers or other signs.',
    joinTryLater:
      'Try again in a little while.',
    joinClosed:
      'It may have been switched off, or copied incorrectly. Ask the person who sent it to you for a new way in.',
    cannotClaim:
      'You could not be let in with this acceptance. Ask your consultant to send you a sign-in link.',
    conversationFinished: 'This conversation has already been finished.',
    conversationActive: 'A conversation is already open. It is shown on this page now.',
    summaryChanged: 'That statement has changed, so your answer was not saved. Read the new wording and answer again.',
    summaryClosed: 'This statement no longer accepts answers. You can copy your text before closing.',
    messageNotValid: 'That message could not be sent. Check that it is not empty, then try again.',
    messageTooLong: 'That message could not be sent. It may be too long: shorten it, or split it into two.',
  },
  notices: {
    signedOut: 'You have been signed out. Ask for a new link below to carry on.',
    signedOutByYou: 'You have signed out.',
    projectGone: 'We could not find that project. Here are the projects you are in.',
  },
  projects: {
    title: 'Your projects',
    sub: 'The ideas you are working on with your consultant.',
    empty: 'There are no projects to show. If you expected one, ask your consultant.',
    open: 'Open project',
  },
  room: {
    conversation: 'Conversation {number}',
    finished: 'Finished',
    active: 'Active',
    finishedOn: 'Finished {date}',
  },
  idea: {
    join: 'Join discussion',
    welcome: 'Welcome, {name}',
    how: 'How this works',
    nextQuestion: 'Your next question',
    startHere: 'Start here',
    replyHint: 'A short answer is fine. Everyone in this project can see your reply.',
    reviewHint: 'Tell us what looks right and what needs changing. Your consultant confirms the details.',
    resumeHint: 'You have an unsent reply on this device.',
    resume: 'Finish your reply',
    question: 'Answer in discussion',
    checkOne: 'Check one point',
    checkMany: 'Check {count} points',
    start: 'Start discussion',
    continue: 'Continue discussion',
    read: 'Read discussion',
    caughtUp: 'You’re up to date.',
    purposeTitle: 'What this is for',
    purposePoints: [
      'Put the idea into simple words together',
      'Answer a few short questions in the discussion, whenever suits you',
      'Look at similar businesses, if that helps',
    ],
    notYetTitle: 'What we are not doing yet',
    notYetPoints: [
      'We are not discussing technical details',
      'We are not finalising a list of features',
      'We are not discussing what the software would cost or how long it would take',
    ],
    flowTitle: 'How it might work, step by step',
    flowSub: 'A first picture, step by step. Tell us in the discussion what is different.',
    unknownStep: 'Not known yet',
    understandingTitle: 'What we understand so far',
    understandingSub: 'What we think so far. None of it is settled.',
    print: 'Print version',
    loadFailed: 'The idea page could not be loaded. Reload the page to try again.',
    unclearTitle: 'What is still unclear',
    unclearSub: 'Questions we would like to ask you in the discussion.',
    noteTitle: 'Please check these',
    note: 'They are notes and assumptions, not agreed requirements. Tell us what is right and what is different.',
    seeSummary: 'Open shared summary',
    similarTitle: 'Similar businesses',
    similarSub: 'Only here to help the conversation. Your idea does not have to match any of them.',
    similarQuestion: 'What would be different about your idea?',
    visit: 'Visit website',
    empty: 'Nothing here yet.',
  },
  discussion: {
    sub: 'Short questions. Answer in your own words, whenever suits you.',
    pickLabel: 'Conversations',
    participants: 'Participants',
    close: 'Close',
    messageLabel: 'Message',
    placeholder: 'Write a message',
    send: 'Send',
    // The send button while an answer option is chosen, and the control that clears the choice.
    sendAnswer: 'Send answer',
    clearAnswer: 'Clear answer',
    answerMissing: 'That option is no longer available. Choose another or clear your selection.',
    finishedAnswerMissing: 'This conversation has finished. The option you chose is no longer available.',
    discardDraft: 'Discard answer',
    mention: 'Mention AI',
    questionAudience: 'Everyone here can read your question.',
    questionPlaceholder: 'Write your question',
    sendQuestion: 'Send question',
    // Over the thread when something arrives while the reader is further up.
    jumpToNew: 'New message',
    // Once, above the message box.
    localDraft: 'Draft saved on this device · Not sent',
    draftFailed: 'Draft not saved. Keep this page open until you send it.',
    audience: 'Everyone in this project can read your reply.',
    readersNote: 'Everyone in this discussion can read your messages.',
    replyMayFollow: 'Sent. A reply may appear here later; there’s no need to wait.',
    // After sending while the assistant is paused: no reply is promised.
    sentPlain: 'Sent. Others will see it when they next look.',
    // Owners only, above the message box, while the AI mode is Off.
    aiPaused: 'The AI assistant is not replying here for now. Your consultant and the others still see your messages.',
    // The assistant's line in the participants list while it is paused.
    assistantPaused: 'Not replying for now',
    translated: 'Translated',
    left: 'no longer in this project',
    // Shown as the writer's name when their account was deleted and their messages stayed.
    formerParticipant: 'Former participant',
    // The AI assistant's line in the participants list.
    assistantRole: 'Asks questions to understand the idea',
    // Burak's menu in the discussion: more actions, and asking the assistant for a draft.
    more: 'More',
    askOff: 'Off in this discussion',
    // Burak's AI mode switch. {mode} is the current mode's name.
    aiMode: 'AI mode',
    aiModeMenu: 'AI mode: {mode}',
    modes: {
      off: 'Off',
      review: 'Review',
      automatic: 'Automatic',
    },
    modeHelp: {
      off: 'The assistant does nothing here. Owners see that it is not replying.',
      review: 'The assistant writes drafts. Nothing goes out until you approve it.',
      automatic: 'The assistant replies by itself when it has something to say.',
    },
    modeOffTitle: 'Turn the AI assistant off?',
    modeOffBody: 'The draft waiting in your queue will be closed, and owners will see that the assistant is not replying.',
    modeOffConfirm: 'Turn off',
    retrying: 'Connection lost. New messages will appear when it is back.',
    finishedNote: 'This conversation is finished. You can read it; to write, choose the current conversation above.',
    finishedWaiting: 'This conversation is finished. You can still read it. If there is more to talk about, your consultant will start a new one.',
    finish: 'Finish conversation',
    finishTitle: 'Finish conversation {number}?',
    finishBody:
      'Nobody will be able to write in it any more, and this cannot be undone. Everyone can still read it.',
    finishConfirm: 'Finish conversation',
    cancel: 'Cancel',
    start: 'Start conversation {number}',
    empty: 'No messages yet. The first question will appear here, or you can write first.',
    firstPrompt: 'Who would you like to help with your idea?',
    firstHint: 'One short sentence is enough. You could start with “I’d like to help…”',
    firstManual: 'Write your first question below.',
    firstDraft: 'Write a question below or review a private AI draft before sharing it.',
    firstPrivate: 'Only you can see the draft until you approve it.',
    draftFirst: 'Draft first question',
    reviewFirst: 'Review draft',
    loading: 'Loading messages…',
    emptyFinished: 'No messages were written in this conversation.',
    finishedNoneConsultant: 'This conversation is finished. You can read it, or start a new one above.',
    answerLeftBehind: 'You left an unsent answer in conversation {number}.',
    viewAnswer: 'View answer',
    draftKept:
      'Your consultant finished this conversation before your message was sent. Your text is still here, so you can copy it.',
    draftKeptConsultant:
      'This conversation was finished before your message was sent. Your text is still here, so you can copy it.',
    charCount: '{count} of {max}',
    newMessage: 'New message from {name}',
    newerTitle: 'A newer conversation has started.',
    newerGo: 'Go to conversation {number}',
    nextTopic: 'Topic of this conversation: {topic}',
    stageLabel: 'Stage',
    stages: {
      understanding: 'Understanding the idea',
      checkingUnderstanding: 'Checking we understood you',
      readyForNext: 'Nearly done here; you can still write',
    },
    // In Burak's finish dialog.
    writeNext: 'Write the snapshot and next topic',
    // Short multiple-choice questions: the app's own two options, and the answer's lines.
    somethingElse: 'Something else',
    notDecided: 'Not decided',
    answerOptions: 'Your answer',
    answerNoteLabel: 'Add a note (optional)',
    answerHint: 'Tap one and press Send answer, or write your own below.',
    answerToEarlier: 'Answer to an earlier question',
  },
  // The page made for printing: the idea and the shared summary together.
  print: {
    button: 'Print or save',
    back: 'Back to the idea',
    date: 'Printed {date}',
    tellUs: 'Tell us in the app whether each one is right.',
    loadFailed: 'This page could not be loaded. Reload the page to try again.',
  },
  summary: {
    title: 'Shared summary',
    sub: 'What is confirmed, what we think so far, and what is still open.',
    confirmed: 'Confirmed',
    confirmedHelp: 'Points your consultant has confirmed.',
    early: 'Early interpretations',
    reviewOne: '1 point needs your feedback.',
    reviewMany: '{count} points need your feedback.',
    reviewDone: 'You’ve reviewed all the current points.',
    reviewTitle: 'For your review',
    needsReview: 'Please check this',
    saved: 'Your feedback is saved.',
    reviewHelp: 'Your consultant confirms the details after you give feedback.',
    earlyHelp: 'What we think you mean. Tell us whether each one is right.',
    open: 'Open questions',
    openHelp: 'Points that are still unclear.',
    awaiting: 'Awaiting confirmation',
    right: 'Right',
    notRight: 'Not right',
    correctionLabel: 'What is different?',
    correctionPlaceholder: 'Write what is different (you can leave this empty)',
    sendCorrection: 'Send',
    cancel: 'Cancel',
    empty: 'Nothing here yet.',
    nothingShared: 'Nothing has been shared yet.',
    loading: 'Loading the summary…',
    loadError: 'We could not load the summary. Try again.',
    takeBack: 'Press your answer again to take it back.',
    retry: 'Try again',
    confirmedBy: 'Confirmed by {name}, {date}',
    sourceDiscussion: 'Source: the discussion',
    sourceConversation: 'Source: conversation {number}',
    sourceInPerson: 'Source: said in person',
    sourceOnPaper: 'Source: written on paper',
    saidBy: 'Said by {names}',
    earlier: 'This answer was for the earlier wording:',
  },
  // The privacy notice page (docs/decisions.md, 2026-12-02 release gate). The name and
  // contact come from the server's settings; the rest is fixed text.
  privacy: {
    link: 'Privacy notice',
    back: 'Back',
    title: 'Privacy notice',
    updated: 'Last updated: 13 December 2026',
    intro:
      'A software consultant uses this app to clarify a business idea together with the people they invite. This page says what is done with your personal data.',
    responsibleTitle: 'Who is responsible',
    responsible: '{name} is responsible for your personal data. “We” on this page means {name}.',
    contact: 'Contact',
    contactError: 'We could not load the contact details. Try again in a little while.',
    sections: [
      {
        title: 'What we keep',
        paragraphs: [],
        points: [
          'Your name and email address, from your invitation or from what you write when you ask to join.',
          'Your language choice.',
          'The messages you write in the discussion, and their translations.',
          'Messages written by the AI assistant. Unless the consultant lets it reply by itself, the consultant checks each one before anyone else sees it.',
          'Drafts, suggestions and notes the AI assistant writes for the consultant about your project. Only the consultant sees them; what he approves may appear on the idea page, in the discussion or in the shared summary.',
          'Your “Right” and “Not right” answers on the shared summary, and any correction you write there.',
          'Statements in the shared summary that the consultant marks as said by you.',
          'The project’s title, introduction and image.',
          'The consultant’s instructions for the assistant on your project, and what he publishes on the idea page and for each conversation.',
          'Sign-in records: the date and time, your browser or device, and your IP address (the number that identifies your internet connection).',
          'If you ask to join through a shared link: the date and time, your browser or device, and your IP address.',
          'When you last opened each project, and when we last emailed you that something was waiting.',
          'A log of actions: who did what and when, with the IP address.',
        ],
      },
      {
        title: 'Why we keep it',
        paragraphs: [
          'We use your name, email address, messages, answers and corrections on the shared summary, and the project’s content because they are needed to do the work you asked the consultant to do (GDPR, Article 6(1)(b)).',
          'We keep sign-in records, records of requests to join and the log of actions, including browser or device details and IP addresses, because we have a legitimate interest in keeping accounts secure (GDPR, Article 6(1)(f)).',
        ],
        points: [],
      },
      {
        title: 'Who sees it',
        paragraphs: [
          'Your messages, and your answers and corrections on the shared summary, are seen by the consultant and the other people in your project, and by nobody else in the app.',
        ],
        points: [],
      },
      {
        title: 'Where it is kept',
        paragraphs: [
          'On a server in Helsinki, Finland (in the EU), rented from Hetzner, a German company. Hetzner’s daily backups stay in the same place.',
        ],
        points: [],
      },
      {
        title: 'Who else handles it',
        paragraphs: ['Two outside services handle some of your data.'],
        points: [
          'Resend sends the sign-in and invitation emails, and an email when something is waiting for you in a project (it names the project, never what anyone wrote). You can turn that email off at any time with the switch in the app. Resend receives your name, your email address and the text of the email, including the one-time link and code when you request a sign-in email. Resend stores this in the United States. The transfer is covered by the EU standard contractual clauses (legal safeguards the EU approves for sending data outside it) and the EU-US Data Privacy Framework.',
          'Anthropic provides the AI assistant, Claude. To suggest questions, we send it the messages in the current conversation, with the names of the people who wrote them (never email addresses), the project’s title and introduction, and the consultant’s instructions for the assistant on that project. To translate, we send it only the text of the one message or correction, with no names and nothing else from the conversation. When the consultant asks the assistant to suggest changes to the shared summary, we also send it the summary itself, with people’s “Right” and “Not right” answers and corrections, the names of the people who gave them, and the names of the people shown as having said a statement. The same summary goes when the consultant asks the assistant to review the conversation. When he asks for background on a topic, we send it the conversation and the topic he types. If the consultant has allowed it for a project, the assistant may itself ask one of these specialists for a view before it drafts a reply; the same conversation goes, and nothing reaches the owners without the consultant’s approval. When he asks for a draft for the idea page or for the next conversation, we send it the conversation, the shared summary as for a review, and any focus he types. Later requests, except translations, also include what he has approved: the “What we understand so far” text and the job flow on the idea page, and the topic and questions for the conversation concerned. Our agreement is with Anthropic Ireland. The data may be processed outside the EU, including in the United States, under the EU standard contractual clauses. Anthropic deletes it within 30 days, except content its safety systems flag as possible misuse, which it keeps for up to 2 years. Anthropic does not use it to train its models.',
        ],
      },
      {
        title: 'How long we keep it',
        paragraphs: [],
        points: [
          'Project data is kept until the consultant deletes the project. If you ask, your own details are deleted sooner, as described under “Your rights”.',
          'Browser or device details and IP addresses from sign-ins and requests to join, and IP addresses in the log of actions, are deleted after 30 days.',
          'Backups are kept for up to 7 days.',
          'Copies of all stored data made before an update or a restore are kept for up to 30 days.',
          'Deleted data can remain in backups for up to 7 days, in the copies made before an update or a restore for up to 30 days. For Anthropic and Resend, see the next point.',
          'Anthropic keeps data as described above. Resend does not say how long it keeps the emails it has sent.',
        ],
      },
      {
        title: 'Cookies',
        paragraphs: [
          'We use only the cookies needed to keep you signed in, to remember a request to join while it waits for an answer, and to protect your account. We do not track you or count visits. Your language choice is remembered in your browser. Your browser keeps unsent messages on this device, including any answer you select and any note you add, until you send them, clear them or sign out. Your browser also remembers that you have seen the line saying others can read your messages.',
        ],
        points: [],
      },
      {
        title: 'Your rights',
        paragraphs: [
          'You can write to the contact above to ask for a copy of your data, to have it corrected, or to have it deleted. We answer within one month (GDPR, Article 12(3)). You can also ask us to limit how we use your data, object to our keeping the sign-in records, records of requests to join and log of actions, or ask for your data in a file you can take elsewhere. You may complain to the data protection authority where you live.',
          'If you ask us to delete your details, we delete your name, email address and language choice, your sign-in records, invitations and requests to join, your place in the project, your answers and corrections on the shared summary, your name where a statement shows you said it, and your entries in the log of actions. We also delete the unpublished suggestions, the drafts for the idea page and the next conversation, and the specialist notes that the assistant wrote about your projects. Its unpublished reply drafts in conversations you wrote in are deleted if you ask for your messages to be deleted too. The statements themselves are the consultant’s and stay. Statements whose wording names you are not changed automatically; ask, and the consultant will reword them. Your messages stay in the conversation with “Former participant” in place of your name, so the conversation still makes sense to the others. If you also ask for your messages to be deleted, we delete them and their translations too, and the links from summary statements to them. Other people’s messages that mention you are not changed.',
        ],
        points: [],
      },
    ] as PrivacySection[],
  },
}

export type Strings = typeof en

export default en
