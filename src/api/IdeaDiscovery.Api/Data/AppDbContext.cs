using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace IdeaDiscovery.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<JoinRequest> JoinRequests => Set<JoinRequest>();
    public DbSet<SignInToken> SignInTokens => Set<SignInToken>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<ProjectInstructionVersion> ProjectInstructionVersions => Set<ProjectInstructionVersion>();
    public DbSet<OutputVersion> OutputVersions => Set<OutputVersion>();
    public DbSet<ProjectImage> ProjectImages => Set<ProjectImage>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<LeadDraft> LeadDrafts => Set<LeadDraft>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
    public DbSet<MessageTranslation> MessageTranslations => Set<MessageTranslation>();
    public DbSet<SummaryStatement> SummaryStatements => Set<SummaryStatement>();
    public DbSet<SummaryStatementVersion> SummaryStatementVersions => Set<SummaryStatementVersion>();
    public DbSet<SummaryStatementSpeaker> SummaryStatementSpeakers => Set<SummaryStatementSpeaker>();
    public DbSet<SummaryReaction> SummaryReactions => Set<SummaryReaction>();
    public DbSet<SummaryCorrectionTranslation> SummaryCorrectionTranslations => Set<SummaryCorrectionTranslation>();
    public DbSet<TranslationSpend> TranslationSpends => Set<TranslationSpend>();
    public DbSet<SummaryProposalRun> SummaryProposalRuns => Set<SummaryProposalRun>();
    public DbSet<SummaryProposal> SummaryProposals => Set<SummaryProposal>();
    public DbSet<SummaryProposalSource> SummaryProposalSources => Set<SummaryProposalSource>();
    public DbSet<AgentRun> AgentRuns => Set<AgentRun>();
    public DbSet<AgentRunSource> AgentRunSources => Set<AgentRunSource>();
    public DbSet<SummaryStatementSource> SummaryStatementSources => Set<SummaryStatementSource>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    // SQLite hands times back with Kind Unspecified. All stored times are UTC,
    // so every DateTime read from the database is marked as UTC.
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        c.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.UiLanguage).HasDefaultValue(Languages.Default);
            e.Property(x => x.EmailNotifications).HasDefaultValue(true);
        });

        b.Entity<Project>(e =>
        {
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.JoinCode).HasMaxLength(64);
            e.HasIndex(x => x.JoinCode).IsUnique();
        });

        b.Entity<JoinRequest>(e =>
        {
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.UncheckedEmail).HasMaxLength(254);
            e.Property(x => x.SecretHash).HasMaxLength(64);
            e.Property(x => x.Device).HasMaxLength(200);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.HasIndex(x => new { x.ProjectId, x.State });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProjectMember>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>();
            e.HasIndex(x => new { x.ProjectId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Invitation>(e =>
        {
            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => x.Email);
            e.Property(x => x.Language).HasDefaultValue(Languages.Default);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AcceptedUserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SignInToken>(e =>
        {
            e.Property(x => x.Purpose).HasConversion<string>();
            e.HasIndex(x => x.TokenHash).IsUnique();
            // Every token belongs to someone: an invitation or a user.
            e.ToTable(t => t.HasCheckConstraint(
                "CK_SignInTokens_Owner",
                "(\"Purpose\" = 'Invitation' AND \"InvitationId\" IS NOT NULL AND \"UserId\" IS NULL) " +
                "OR (\"Purpose\" = 'SignIn' AND \"UserId\" IS NOT NULL AND \"InvitationId\" IS NULL)"));
            e.HasOne<Invitation>().WithMany().HasForeignKey(x => x.InvitationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<UserSession>(e =>
        {
            e.Property(x => x.Device).HasMaxLength(200);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.HasIndex(x => x.UserId);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProjectInstructionVersion>(e =>
        {
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<OutputVersion>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>();
            e.Property(x => x.State).HasConversion<string>();
            e.HasIndex(x => new { x.ProjectId, x.Kind, x.Number }).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProjectImage>(e =>
        {
            e.HasKey(x => x.ProjectId);
            e.Property(x => x.Version).HasMaxLength(64);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Conversation>(e =>
        {
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.AiMode).HasConversion<string>().HasDefaultValue(AiMode.Review).HasSentinel(AiMode.Review);
            e.Property(x => x.Stage).HasConversion<string>()
                .HasDefaultValue(ConversationStage.Understanding).HasSentinel(ConversationStage.Understanding);
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            // At most one Active conversation per project, enforced here and
            // not left to application code.
            e.HasIndex(x => x.ProjectId, "IX_Conversations_ProjectId_Active")
                .IsUnique()
                .HasFilter("\"State\" = 'Active'");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.StartedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.FinishedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Message>(e =>
        {
            e.Property(x => x.AuthorKind).HasConversion<string>().HasDefaultValue(MessageAuthorKind.Person);
            e.HasIndex(x => new { x.ConversationId, x.Sequence }).IsUnique();
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.AnswersOptionId);
            e.HasOne<QuestionOption>().WithMany().HasForeignKey(x => x.AnswersOptionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Question>(e =>
        {
            e.HasIndex(x => x.MessageId).IsUnique();
            e.HasIndex(x => x.ConversationId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<QuestionOption>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>();
            e.HasIndex(x => new { x.QuestionId, x.Position }).IsUnique();
            e.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LeadDraft>(e =>
        {
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.Trigger).HasConversion<string>();
            e.Property(x => x.Mode).HasConversion<string>().HasDefaultValue(AiMode.Review).HasSentinel(AiMode.Review);
            e.Property(x => x.PromptVersion).HasMaxLength(32);
            e.Property(x => x.FailureReason).HasMaxLength(64);
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasIndex(x => new { x.ConversationId, x.CreatedAt });
            e.HasIndex(x => x.State);
            // At most one open draft per conversation, enforced here and not
            // left to application code (two owners posting at once).
            e.HasIndex(x => x.ConversationId, "IX_LeadDrafts_ConversationId_Open")
                .IsUnique()
                .HasFilter("\"State\" IN ('Queued', 'Drafting', 'Ready')");
            // Approving twice publishes once.
            e.HasIndex(x => x.PublishedMessageId).IsUnique();
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.AnswersMessageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.PublishedMessageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<MessageTranslation>(e =>
        {
            e.HasIndex(x => new { x.MessageId, x.Language }).IsUnique();
            e.HasIndex(x => x.UpdatedAt);
            e.Property(x => x.State).HasConversion<string>();
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryCorrectionTranslation>(e =>
        {
            e.HasIndex(x => new { x.ReactionId, x.Language }).IsUnique();
            e.HasIndex(x => x.UpdatedAt);
            e.Property(x => x.State).HasConversion<string>();
            e.HasOne<SummaryReaction>().WithMany().HasForeignKey(x => x.ReactionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TranslationSpend>(e =>
        {
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.UserId, x.At });
        });

        b.Entity<SummaryStatement>(e =>
        {
            e.Property(x => x.Group).HasConversion<string>();
            e.Property(x => x.Source).HasConversion<string>();
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ConfirmedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.RemovedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryStatementVersion>(e =>
        {
            e.HasIndex(x => new { x.StatementId, x.Version }).IsUnique();
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ChangedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryStatementSpeaker>(e =>
        {
            e.HasKey(x => new { x.StatementId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryReaction>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>();
            e.Property(x => x.Correction).HasMaxLength(1000);
            e.Property(x => x.CorrectionLanguage).HasMaxLength(16);
            e.HasIndex(x => new { x.StatementId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryProposalRun>(e =>
        {
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.PromptVersion).HasMaxLength(32);
            e.Property(x => x.FailureReason).HasMaxLength(64);
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasIndex(x => x.State);
            // At most one open run per project, enforced here and not left to application code.
            e.HasIndex(x => x.ProjectId, "IX_SummaryProposalRuns_ProjectId_Open")
                .IsUnique()
                .HasFilter("\"State\" IN ('Queued', 'Drafting')");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryProposal>(e =>
        {
            e.Property(x => x.Action).HasConversion<string>();
            e.Property(x => x.Group).HasConversion<string>();
            e.Property(x => x.State).HasConversion<string>();
            e.HasIndex(x => new { x.ProjectId, x.State });
            e.HasIndex(x => x.RunId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SummaryProposalRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.ResultStatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryProposalSource>(e =>
        {
            e.HasKey(x => new { x.ProposalId, x.MessageId });
            e.HasIndex(x => x.MessageId);
            e.HasOne<SummaryProposal>().WithMany().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AgentRun>(e =>
        {
            e.Property(x => x.Role).HasConversion<string>();
            e.Property(x => x.Trigger).HasConversion<string>();
            e.Property(x => x.State).HasConversion<string>();
            e.Property(x => x.Purpose).HasMaxLength(500);
            e.Property(x => x.PromptVersion).HasMaxLength(32);
            e.Property(x => x.FailureReason).HasMaxLength(64);
            e.HasIndex(x => new { x.ProjectId, x.CreatedAt });
            e.HasIndex(x => x.State);
            // At most one open run per role per project, enforced here and not left to application code.
            e.HasIndex(x => new { x.ProjectId, x.Role }, "IX_AgentRuns_ProjectId_Role_Open")
                .IsUnique()
                .HasFilter("\"State\" IN ('Queued', 'Drafting')");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedById).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AgentRunSource>(e =>
        {
            e.HasKey(x => new { x.RunId, x.MessageId });
            e.HasIndex(x => x.MessageId);
            e.HasOne<AgentRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SummaryStatementSource>(e =>
        {
            e.HasKey(x => new { x.StatementId, x.MessageId });
            e.HasIndex(x => x.MessageId);
            e.HasOne<SummaryStatement>().WithMany().HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AuditEvent>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ProjectId);
        });
    }
}
