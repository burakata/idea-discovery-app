namespace IdeaDiscovery.Api.Data;

// Enums are stored as strings, so the database stays readable and reordering
// the members later cannot change what a stored value means.
public enum MemberRole { Consultant, Owner }

public enum ConversationState { Active, Finished }

public enum TokenPurpose { Invitation, SignIn }

public enum MessageAuthorKind { Person, Assistant }

public enum LeadDraftState { Queued, Drafting, Ready, NoReply, Failed, Approved, Rejected, Closed, Published }

// What the Lead may do in a conversation: Off is silent, Review drafts for Burak's
// approval, Automatic posts its chat replies itself. Only Burak changes it.
public enum AiMode { Off, Review, Automatic }

// Specialist: Burak sent a specialist's suggested text to his queue (see AgentRunId).
public enum LeadDraftTrigger { OwnerMessage, Consultant, Mention, Specialist }

// Times are UTC DateTime, because SQLite cannot order DateTimeOffset.
// Languages are the codes in Languages.All.
public class User
{
    public Guid Id { get; set; }
    // Lower-case and trimmed; use Emails.Normalise before storing or comparing.
    // Null for a person who joined by asking: nothing they typed becomes an
    // address. A null email never matches any email lookup.
    public string? Email { get; set; }
    public string DisplayName { get; set; } = "";
    public string UiLanguage { get; set; } = Languages.Default;
    public bool IsConsultant { get; set; }
    // The one switch for the emails that say something waits for this person (R21). On by default.
    public bool EmailNotifications { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

public class Project
{
    public Guid Id { get; set; }
    public string TitleEn { get; set; } = "";
    public string TitleTr { get; set; } = "";
    public string IntroEn { get; set; } = "";
    public string IntroTr { get; set; } = "";
    // The only way to read a bilingual field by language: callers never pick a
    // column. Phase 1 stores the English and Turkish pair in these columns; a third
    // language needs a translations table behind this lookup. An unsupported
    // language gets the English text.
    public string Title(string? language) => Languages.Resolve(language) == Languages.Default ? TitleEn : TitleTr;
    public string Intro(string? language) => Languages.Resolve(language) == Languages.Default ? IntroEn : IntroTr;
    public string Status { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    // Ask to join: switched on by Burak per project.
    public bool AskToJoinEnabled { get; set; }
    // Random 128-bit base64url code in the project link. Not a credential, so it
    // is stored as is and Burak can see the link again. Null until first switched on.
    public string? JoinCode { get; set; }
    // Burak's switch: the Lead may privately ask one specialist before it drafts, in Review mode only.
    public bool LeadMayConsult { get; set; }
}

// Burak's instructions for the AI on one project (decision R11): free text in both languages,
// never updated; each change is a new row with the next Number. The current instructions are
// the project's highest Number; none = no instructions. An empty pair means they were removed.
public class ProjectInstructionVersion
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    // 1, 2, 3 ... within the project.
    public int Number { get; set; }
    public string TextEn { get; set; } = "";
    public string TextTr { get; set; } = "";
    // The only way to read the pair by language, as for Project.Title.
    public string Text(string? language) => Languages.Resolve(language) == Languages.Default ? TextEn : TextTr;
    public bool HasText => Languages.All.Any(code => Text(code).Length > 0);
    public DateTime CreatedAt { get; set; }
    // Null once that person's account is deleted by hand.
    public Guid? CreatedById { get; set; }
}

public enum OutputKind { JobFlow, SimilarBusinesses, IdeaSnapshot, NextGuide }

// Where Burak says a conversation stands (PRD R25). No percentage.
public enum ConversationStage { Understanding, CheckingUnderstanding, ReadyForNext }

public enum OutputState { Draft, Approved, Rejected }

// One version of something the idea page or the discussion shows owners (PRD section 9's
// Output and OutputVersion in one table: an output is a project and a kind). The content is
// normalised JSON checked where it came in. An Approved version is never updated; a change is
// a new row with the next Number. Owners see the highest Approved Number of each kind.
public class OutputVersion
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public OutputKind Kind { get; set; }
    // 1, 2, 3 ... within the project and kind.
    public int Number { get; set; }
    public string ContentJson { get; set; } = "";
    public OutputState State { get; set; }
    // The conversation a version came from; null for what Burak typed.
    public Guid? ConversationId { get; set; }
    // Which conversation a next guide is for (it may not have started yet); null for other kinds.
    public int? ConversationNumber { get; set; }
    // Null once that person's account is deleted by hand.
    public Guid? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    // The Summary Editor's run that drafted this version; null for what Burak typed. A Draft or
    // Rejected version is Burak's only, and takes its place in the numbering when he approves it.
    public Guid? AgentRunId { get; set; }
    // For a draft: the latest approved number of the same output when its run read the project.
    public int BasedOnNumber { get; set; }
}

// A project's one image, always re-encoded WebP. Kept apart from Project so
// project reads never load the bytes. Version changes on every replacement.
public class ProjectImage
{
    public Guid ProjectId { get; set; }
    public string ContentType { get; set; } = "image/webp";
    public byte[] Bytes { get; set; } = [];
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string Version { get; set; } = "";
}

public enum JoinRequestState { Pending, Approved, Rejected }

// A person's request to join a project. Nothing typed here is a verified fact.
public class JoinRequest
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    // Never used to send anything and never copied to the account.
    public string? UncheckedEmail { get; set; }
    // HMAC of the secret in the asking browser's cookie.
    public string SecretHash { get; set; } = "";
    public string? Device { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public JoinRequestState State { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public Guid? UserId { get; set; }
    public DateTime? ApprovedUntil { get; set; }
    public DateTime? ClaimedAt { get; set; }
}

public class ProjectMember
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    // Descriptive only. It never grants consultant powers: access checks use
    // User.IsConsultant, which comes from configuration.
    public MemberRole Role { get; set; }
    public DateTime JoinedAt { get; set; }
    // When this member last opened the project's room (written at most every 5 minutes), and when
    // the last "something is waiting" email for it was claimed. See Notifications/NotificationRules.
    public DateTime? LastOpenedAt { get; set; }
    public DateTime? NotifiedAt { get; set; }
}

public class Invitation
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Email { get; set; } = "";
    // Entered by Burak; owners cannot change it.
    public string DisplayName { get; set; } = "";
    // A code from Languages.All: the language of the email and of the account it creates.
    public string Language { get; set; } = Languages.Default;
    // No role: an invitation can only make an owner.
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public Guid? AcceptedUserId { get; set; }
}

public class SignInToken
{
    public Guid Id { get; set; }
    // Hash of the token. The raw token is never stored.
    public string TokenHash { get; set; } = "";
    // Only a requested sign-in email also offers a short code. Both spend this row.
    public string? CodeHash { get; set; }
    public int FailedCodeAttempts { get; set; }
    public TokenPurpose Purpose { get; set; }
    public Guid? InvitationId { get; set; }
    public Guid? UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public class UserSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    // The browser's User-Agent (cut short) and the connection's address, so
    // Burak can tell one sign-in from another. Both are personal data.
    public string? Device { get; set; }
    public string? IpAddress { get; set; }
}

public class Conversation
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public int Number { get; set; }
    public ConversationState State { get; set; }
    public DateTime StartedAt { get; set; }
    public Guid StartedById { get; set; }
    public DateTime? FinishedAt { get; set; }
    public Guid? FinishedById { get; set; }
    public AiMode AiMode { get; set; } = AiMode.Review;
    public ConversationStage Stage { get; set; } = ConversationStage.Understanding;
    // Burak's ongoing "stay high-level" instruction: while on, every Lead request here carries it.
    public bool StayHighLevel { get; set; }
}

public class Message
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public MessageAuthorKind AuthorKind { get; set; }
    // Null only for the assistant's approved messages.
    public Guid? AuthorId { get; set; }
    // 1, 2, 3 ... within the conversation: the exact order and the polling cursor.
    public int Sequence { get; set; }
    // Stored as written and never changed.
    public string Text { get; set; } = "";
    public string Language { get; set; } = Languages.Default;
    public DateTime CreatedAt { get; set; }
    // The option this message answers (a person's answer to a multiple-choice question); null otherwise.
    public Guid? AnswersOptionId { get; set; }
}

// The Lead's draft: one request and its result. Private to Burak until it is
// approved, when its text is copied into a Message. It never holds the
// assembled prompt or context (PRD section 10).
public class LeadDraft
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ConversationId { get; set; }
    public LeadDraftState State { get; set; }
    public LeadDraftTrigger Trigger { get; set; }
    // The conversation's AI mode when the draft was created; only Automatic drafts post themselves.
    public AiMode Mode { get; set; } = AiMode.Review;
    // The owner message that triggered it; null when Burak asked.
    public Guid? AnswersMessageId { get; set; }
    public Guid? RequestedById { get; set; }
    // The specialist run whose suggested text this draft holds; null for the Lead's own drafts.
    public Guid? AgentRunId { get; set; }
    // The specialist run the Lead itself asked for before writing this draft (the private consult);
    // null when it asked none. Not a foreign key: a run deleted by a clean-up leaves a harmless id.
    public Guid? ConsultRunId { get; set; }
    // The facilitator command Burak asked with (clarify, real-example, pause-questions or correct); null otherwise.
    public string? Command { get; set; }
    // The last message sequence the draft read; a newer message makes it stale.
    public int SeenSequence { get; set; }
    // A short hash of the prompt file the draft was written with.
    public string PromptVersion { get; set; } = "";
    // The number of the project's instructions the draft's context carried; null when none.
    public int? InstructionsVersion { get; set; }
    public string Language { get; set; } = Languages.Default;
    // The text as it stands: the model's, or Burak's edit once approved.
    public string? Text { get; set; }
    // The model's text; only the by-hand deletion of a person replaces it with Text.
    public string? OriginalText { get; set; }
    // The options offered with the question, as JSON (QuestionOptions.ToJson); null for a plain question.
    // The Lead's, or Burak's once he has edited them.
    public string? OptionsJson { get; set; }
    public string? FailureReason { get; set; }
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? PublishedMessageId { get; set; }
}

// A multiple-choice question: the assistant's message, offered with options. Written in the
// same transaction as the message (LeadPublisher); never changed. An answer is the person's own
// message that links to an option (Message.AnswersOptionId), never a decision.
public class Question
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ConversationId { get; set; }
    // One question per message.
    public Guid MessageId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum QuestionOptionKind { Given, SomethingElse, NotDecided }

public class QuestionOption
{
    public Guid Id { get; set; }
    public Guid QuestionId { get; set; }
    // Order within the question: the given options, then "Something else", then "Not decided".
    public int Position { get; set; }
    public QuestionOptionKind Kind { get; set; }
    // Only a given option has text; the two the app adds are worded by the client.
    public string? TextEn { get; set; }
    public string? TextTr { get; set; }

    // Phase 1 keeps the pair in these columns, as the project's fields do. Read through here.
    public string? Text(string? language) => Languages.Resolve(language) == Languages.Default ? TextEn : TextTr;

    public void SetText(string language, string text)
    {
        if (Languages.Resolve(language) == Languages.Default) TextEn = text; else TextTr = text;
    }
}

// How one attempt to translate a message into one language ended. A row exists only
// after an attempt: Done has the text, SameLanguage means the message is already
// written in that language, Failed has a short reason and is tried again later.
public enum TranslationState { Done, SameLanguage, Failed }

public class MessageTranslation
{
    public Guid Id { get; set; }
    public Guid MessageId { get; set; }
    public string Language { get; set; } = Languages.Default;
    public TranslationState State { get; set; } = TranslationState.Done;
    // Only a Done translation has text.
    public string? Text { get; set; }
    public int Attempts { get; set; }
    // A short code (timeout, refusal, invalid_output, ...), never provider text.
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// The translation of an owner's correction on the shared summary, shaped like a message's.
public class SummaryCorrectionTranslation
{
    public Guid Id { get; set; }
    public Guid ReactionId { get; set; }
    public string Language { get; set; } = Languages.Default;
    public TranslationState State { get; set; } = TranslationState.Done;
    public string? Text { get; set; }
    public int Attempts { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// Model calls whose translation rows are gone (the correction changed or was taken back, or the
// answer came too late to keep). The daily cap still counts them, and so does the author's own
// daily limit.
public class TranslationSpend
{
    public Guid Id { get; set; }
    // Whose words the spent call translated; null for spends from before this was recorded.
    public Guid? UserId { get; set; }
    public int Attempts { get; set; }
    public DateTime At { get; set; }
}

// The shared summary. Early and Open statements are Burak's proposals; only Burak moves
// one to Confirmed. Where the words came from is recorded with each statement.
public enum SummaryGroup { Early, Open, Confirmed }

public enum SummarySource { Discussion, InPerson, OnPaper }

public enum SummaryReactionKind { Right, NotRight }

public class SummaryStatement
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    // The active conversation when it was added, else the project's latest; null when none.
    public Guid? ConversationId { get; set; }
    public SummaryGroup Group { get; set; }
    // Typed by Burak in both languages, never machine-translated. Read through Text.
    public string TextEn { get; set; } = "";
    public string TextTr { get; set; } = "";
    public string Text(string? language) => Languages.Resolve(language) == Languages.Default ? TextEn : TextTr;
    public void SetText(string language, string text)
    {
        if (Languages.Resolve(language) == Languages.Default) TextEn = text; else TextTr = text;
    }
    public SummarySource Source { get; set; }
    // 1, then one more for each change of wording.
    public int Version { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? ConfirmedById { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public Guid? RemovedById { get; set; }
    public DateTime? RemovedAt { get; set; }
}

// Every wording a statement has had, so a reaction can say which one it was about.
public class SummaryStatementVersion
{
    public Guid Id { get; set; }
    public Guid StatementId { get; set; }
    public int Version { get; set; }
    public string TextEn { get; set; } = "";
    public string TextTr { get; set; } = "";
    public string Text(string? language) => Languages.Resolve(language) == Languages.Default ? TextEn : TextTr;
    public void SetText(string language, string text)
    {
        if (Languages.Resolve(language) == Languages.Default) TextEn = text; else TextTr = text;
    }
    public Guid ChangedById { get; set; }
    public DateTime ChangedAt { get; set; }
    public Guid? ConversationId { get; set; }
}

// "Said by": an owner whose words the statement rests on. Optional.
public class SummaryStatementSpeaker
{
    public Guid StatementId { get; set; }
    public Guid UserId { get; set; }
}

public class SummaryReaction
{
    public Guid Id { get; set; }
    public Guid StatementId { get; set; }
    public Guid UserId { get; set; }
    public SummaryReactionKind Kind { get; set; }
    // The owner's own words, stored as written. Only with NotRight.
    public string? Correction { get; set; }
    // The author's UI language when they wrote it, as for messages.
    public string? CorrectionLanguage { get; set; }
    // The wording of the statement that was reacted to.
    public int StatementVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// A request for the Lead's suggestions to the shared summary, and how it ended. Only Burak asks;
// one model call per run, in the worker's queue with the chat drafts. A run never changes the
// summary: its proposals wait for Burak.
public enum SummaryProposalRunState { Queued, Drafting, Done, Failed, Closed }

public class SummaryProposalRun
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    // The conversation the run reads: the active one, else the latest.
    public Guid ConversationId { get; set; }
    public Guid? RequestedById { get; set; }
    public SummaryProposalRunState State { get; set; }
    public int Attempts { get; set; }
    // A short hash of the prompt file the run was written with.
    public string PromptVersion { get; set; } = "";
    // The number of the project's instructions the run's context carried; null when none.
    public int? InstructionsVersion { get; set; }
    // The last message sequence the run read; a person's newer message makes its proposals stale.
    public int SeenSequence { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum SummaryProposalAction { Add, Reword }

public enum SummaryProposalState { Ready, Approved, Rejected, Closed }

// One suggested change. Private to Burak until he approves it, when it goes through the same
// code as his own add and edit. TextEn / TextTr are what he approved (the model's until then);
// the Original columns are always the model's.
public class SummaryProposal
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    // The model's order within its run.
    public int Position { get; set; }
    public SummaryProposalAction Action { get; set; }
    // Early or Open only.
    public SummaryGroup Group { get; set; }
    public string TextEn { get; set; } = "";
    public string TextTr { get; set; } = "";
    public string OriginalTextEn { get; set; } = "";
    public string OriginalTextTr { get; set; } = "";
    public string Text(string? language) => Languages.Resolve(language) == Languages.Default ? TextEn : TextTr;
    public string OriginalText(string? language) => Languages.Resolve(language) == Languages.Default ? OriginalTextEn : OriginalTextTr;
    // What the model wrote: the working text and the original start the same.
    public void SetModelText(string language, string text)
    {
        if (Languages.Resolve(language) == Languages.Default) { TextEn = text; OriginalTextEn = text; }
        else { TextTr = text; OriginalTextTr = text; }
    }
    public void SetText(string language, string text)
    {
        if (Languages.Resolve(language) == Languages.Default) TextEn = text; else TextTr = text;
    }
    // A reword: the statement, and the version of it the run read.
    public Guid? StatementId { get; set; }
    public int? StatementVersion { get; set; }
    // The statement's UpdatedAt when the run read it: any later change (group, said by, source) refuses the approval.
    public DateTime? StatementUpdatedAt { get; set; }
    public SummaryProposalState State { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? ResultStatementId { get; set; }
    public DateTime CreatedAt { get; set; }
}

// The messages a proposal rests on, and later the messages a statement rests on.
public class SummaryProposalSource
{
    public Guid ProposalId { get; set; }
    public Guid MessageId { get; set; }
}

public class SummaryStatementSource
{
    public Guid StatementId { get; set; }
    public Guid MessageId { get; set; }
}

// One run of a private specialist (the Clarity Reviewer, the Domain Specialist or the Summary Editor). Only Burak asks;
// one model call per run, in the worker's queue with the drafts and summary runs. Every run is
// Burak-only: no owner read carries it and the Lead's context never includes its result.
public enum AgentRole { ClarityReviewer, DomainSpecialist, SummaryEditor, VisualMapper }

// Only Consultant for now; the Lead and the assistant may call a specialist later.
public enum AgentRunTrigger { Consultant, Lead }

public enum AgentRunState { Queued, Drafting, Done, Failed }

public class AgentRun
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    // The conversation the run reads: the active one, else the latest.
    public Guid ConversationId { get; set; }
    public AgentRole Role { get; set; }
    public AgentRunTrigger Trigger { get; set; }
    // The Domain Specialist's topic (at most 500 characters), or the reviewer's facilitator focus (find-gaps,
    // check-agreement or review-pacing); null for a plain reviewer run. A run that drafts an output keeps
    // which one here (see DraftTask).
    public string? Purpose { get; set; }
    public Guid? RequestedById { get; set; }
    public AgentRunState State { get; set; }
    public int Attempts { get; set; }
    // A short hash of the prompt file the run was written with.
    public string PromptVersion { get; set; } = "";
    // The number of the project's instructions the run's context carried; null when none.
    public int? InstructionsVersion { get; set; }
    // The first and last message sequence the run read; a person's newer message makes it stale.
    public int ContextFirstSequence { get; set; }
    public int SeenSequence { get; set; }
    // How many of the oldest messages the budget left out.
    public int ContextLeftOut { get; set; }
    public bool SummaryIncluded { get; set; }
    // The checked answer, as JSON; null until Done.
    public string? ResultJson { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// The messages a run's result cites (checked against the messages it was sent).
public class AgentRunSource
{
    public Guid RunId { get; set; }
    public Guid MessageId { get; set; }
}

public class AuditEvent
{
    public Guid Id { get; set; }
    public string Action { get; set; } = "";
    // Plain values, not foreign keys: the log must outlive what it describes.
    public Guid? ActorUserId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}

public static class Emails
{
    public static string Normalise(string email) => email.Trim().ToLowerInvariant();
}
