using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Translations;

// Translates stored messages, and owners' corrections on the shared summary, one at a time,
// into every other language. The database holds the work: a (text, language) pair with no
// row yet, or one whose last attempt failed and is due again. The model sees only that one
// text. The text itself is never changed, except that a SameLanguage answer corrects its
// language label. Nothing here can fail a message or reach a draft. Logs say what happened,
// never what was in it.
public sealed class TranslationWorker(
    IServiceScopeFactory scopes, ITranslationModel model, AiSettings ai, TranslationPrompt prompt,
    TranslationQueue queue, TimeProvider clock, ILogger<TranslationWorker> log) : BackgroundService
{
    // Real time, so it works whatever the app's clock says.
    public static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(3);

    // What the model answers, exactly, when the message is already in the target language.
    public const string SameLanguageMarker = "SAME_LANGUAGE";

    public const int MaxAttempts = 3;
    // A text too long for the model's limit would be cut off again: this failure is final, not retried.
    private const string CutOff = "max_tokens";
    // The author's daily limit was reached, so no call was made: also final, not retried.
    public const string PersonLimit = "cap_reached";

    // A translation can be longer than its message.
    public const int MaxTranslationLength = 12_000;

    private bool _capWarned;

    protected override Task ExecuteAsync(CancellationToken stop) =>
        OpsLog.RunWorkerAsync(log, nameof(TranslationWorker), () => RunAsync(stop));

    private async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (await ProcessOneAsync(stop)) continue;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogWarning("The translation worker hit a problem ({Error}).", ex.GetType().Name);
            }
            try { await queue.WaitAsync(PollEvery, stop); }
            catch (OperationCanceledException) { break; }
        }
    }

    // A message (Correction false) or an owner's correction, which is a reaction's text. At is
    // when the text was written; corrections have no Sequence.
    private sealed record Item(Guid SourceId, bool Correction, string Target, DateTime At, int Sequence);

    // The text sent to the model: the one message, escaped so it cannot close its block.
    internal static string ContentFor(string text, string target) =>
        $"<message>\n{LeadContext.EscapeText(text)}\n</message>\nTranslate into the language with the code \"{target}\".";

    // True when it handled an attempt, so the loop looks for the next one at once.
    private async Task<bool> ProcessOneAsync(CancellationToken stop)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;

        // Past the cap nothing is called and nothing stored: the pair is tried later.
        var since = now.AddDays(-1);
        var attemptsToday =
            (await db.MessageTranslations.AsNoTracking().Where(t => t.UpdatedAt >= since)
                .SumAsync(t => (int?)t.Attempts, stop) ?? 0)
            + (await db.SummaryCorrectionTranslations.AsNoTracking().Where(t => t.UpdatedAt >= since)
                .SumAsync(t => (int?)t.Attempts, stop) ?? 0)
            + (await db.TranslationSpends.AsNoTracking().Where(t => t.At >= since)
                .SumAsync(t => (int?)t.Attempts, stop) ?? 0);
        if (attemptsToday >= ai.MaxDraftsPerDay)
        {
            if (!_capWarned) log.LogWarning("The daily cap for translations was reached.");
            _capWarned = true;
            return false;
        }
        _capWarned = false;

        var item = await NextAsync(db, now, stop);
        if (item is null) return false;

        var text = item.Correction
            ? await db.SummaryReactions.AsNoTracking().Where(r => r.Id == item.SourceId)
                .Select(r => r.Correction).SingleOrDefaultAsync(stop)
            : await db.Messages.AsNoTracking().Where(m => m.Id == item.SourceId)
                .Select(m => m.Text).SingleOrDefaultAsync(stop);
        if (text is null) return true; // taken back or deleted since it was picked

        // Only for the log line: a message names its conversation and project, a correction its project only.
        var (projectId, conversationId) = item.Correction
            ? (await db.SummaryReactions.AsNoTracking().Where(r => r.Id == item.SourceId)
                .Join(db.SummaryStatements, r => r.StatementId, st => st.Id, (r, st) => (Guid?)st.ProjectId)
                .SingleOrDefaultAsync(stop), (Guid?)null)
            : (await db.Messages.AsNoTracking().Where(m => m.Id == item.SourceId)
                .Join(db.Conversations, m => m.ConversationId, c => c.Id, (m, c) => new { c.ProjectId, ConversationId = c.Id })
                .Select(x => new ValueTuple<Guid?, Guid?>(x.ProjectId, x.ConversationId)).SingleOrDefaultAsync(stop));
        var author = await AuthorOfAsync(db, item, stop);
        if (author is { } person && await IsOverPersonLimitAsync(db, person, since, stop))
        {
            await StoreCapReachedAsync(db, item);
            log.AiCall(LogLevel.Warning, OpsLog.Translation, OpsLog.CapReached, projectId, conversationId, item.SourceId, ai.Model, 0,
                "person_cap", null);
            return true;
        }

        string? output = null;
        string? failure = null;
        string? errorType = null;
        int? status = null;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            limit.CancelAfter(TimeSpan.FromSeconds(ai.TimeoutSeconds));
            try
            {
                output = await model.TranslateAsync(
                    new TranslationRequest(prompt.Text, ContentFor(text, item.Target), item.Target, text), limit.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
            catch (OperationCanceledException) { failure = "timeout"; }
            catch (LeadModelException ex) { (failure, status) = (ex.Reason, ex.Status); }
            catch (Exception ex)
            {
                // The type only: provider messages can echo what was sent.
                (failure, errorType) = ("error", ex.GetType().Name);
            }
        }
        var duration = OpsLog.Since(started);

        var (state, translation, invalid) = failure is null ? Interpret(output!) : (TranslationState.Failed, null, failure);
        // Failed outcomes are tried again by the poll until MaxAttempts, so each line is one attempt.
        log.AiCall(state == TranslationState.Failed ? LogLevel.Warning : LogLevel.Information, OpsLog.Translation,
            state == TranslationState.Failed ? OpsLog.Failed : OpsLog.Ok, projectId, conversationId, item.SourceId, ai.Model,
            duration, errorType ?? invalid ?? "none", status);
        await StoreAsync(db, item, text, state, translation, invalid, author);
        return true;
    }

    // Whose words the text is, when that person is limited: an owner who wrote the message, or
    // reacted with the correction. Null for the assistant's messages and for the consultant, who
    // are never limited.
    private static async Task<Guid?> AuthorOfAsync(AppDbContext db, Item item, CancellationToken stop)
    {
        Guid? author = item.Correction
            ? await db.SummaryReactions.AsNoTracking().Where(r => r.Id == item.SourceId)
                .Select(r => (Guid?)r.UserId).SingleOrDefaultAsync(stop)
            : await db.Messages.AsNoTracking()
                .Where(m => m.Id == item.SourceId && m.AuthorKind == MessageAuthorKind.Person)
                .Select(m => m.AuthorId).SingleOrDefaultAsync(stop);
        if (author is not { } person) return null;
        var consultant = await db.Users.AsNoTracking().Where(u => u.Id == person)
            .Select(u => u.IsConsultant).SingleOrDefaultAsync(stop);
        return consultant ? null : person;
    }

    // The person's model calls for translations in the last day. Deliberately across all projects
    // (no project filter): the limit protects the app-wide daily pool, which every project shares.
    // Rows refused for this limit have no attempts, so they add nothing.
    private async Task<bool> IsOverPersonLimitAsync(AppDbContext db, Guid person, DateTime since, CancellationToken stop)
    {
        var used =
            (await (from t in db.MessageTranslations.AsNoTracking()
                    join m in db.Messages.AsNoTracking() on t.MessageId equals m.Id
                    where m.AuthorKind == MessageAuthorKind.Person && m.AuthorId == person && t.UpdatedAt >= since
                    select (int?)t.Attempts).SumAsync(stop) ?? 0)
            + (await (from t in db.SummaryCorrectionTranslations.AsNoTracking()
                    join r in db.SummaryReactions.AsNoTracking() on t.ReactionId equals r.Id
                    where r.UserId == person && t.UpdatedAt >= since
                    select (int?)t.Attempts).SumAsync(stop) ?? 0)
            + (await db.TranslationSpends.AsNoTracking().Where(t => t.UserId == person && t.At >= since)
                .SumAsync(t => (int?)t.Attempts, stop) ?? 0);
        return used >= ai.MaxTranslationsPerPersonPerDay;
    }

    // No model call: the pair is final, so the original stays shown alone. A new row has no
    // attempts, so it adds nothing to any count; a row that failed before keeps the attempts it made and
    // its UpdatedAt, so those real calls are not counted again for another day.
    private async Task StoreCapReachedAsync(AppDbContext db, Item item)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await Retrying(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the row twice
            if (item.Correction)
            {
                var changed = await db.SummaryCorrectionTranslations
                    .Where(t => t.ReactionId == item.SourceId && t.Language == item.Target)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.State, TranslationState.Failed)
                        .SetProperty(t => t.Text, (string?)null).SetProperty(t => t.FailureReason, PersonLimit));
                if (changed > 0) return 0;
                db.SummaryCorrectionTranslations.Add(new SummaryCorrectionTranslation
                {
                    Id = Guid.NewGuid(), ReactionId = item.SourceId, Language = item.Target, State = TranslationState.Failed,
                    Attempts = 0, FailureReason = PersonLimit, CreatedAt = now, UpdatedAt = now,
                });
            }
            else
            {
                var changed = await db.MessageTranslations
                    .Where(t => t.MessageId == item.SourceId && t.Language == item.Target)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.State, TranslationState.Failed)
                        .SetProperty(t => t.Text, (string?)null).SetProperty(t => t.FailureReason, PersonLimit));
                if (changed > 0) return 0;
                db.MessageTranslations.Add(new MessageTranslation
                {
                    Id = Guid.NewGuid(), MessageId = item.SourceId, Language = item.Target, State = TranslationState.Failed,
                    Attempts = 0, FailureReason = PersonLimit, CreatedAt = now, UpdatedAt = now,
                });
            }
            await db.SaveChangesAsync();
            return 0;
        });
    }

    // The marker alone means the message is already in the target language. Otherwise the
    // text is cleaned like a message (longer allowed); empty, too long or with the marker
    // among other text is not a translation.
    public static (TranslationState State, string? Text, string? Failure) Interpret(string output)
    {
        if (output.Trim() == SameLanguageMarker) return (TranslationState.SameLanguage, null, null);
        var cleaned = output.Contains(SameLanguageMarker, StringComparison.Ordinal)
            ? null
            : ConversationEndpoints.Clean(output, MaxTranslationLength);
        return cleaned is null
            ? (TranslationState.Failed, null, "invalid_output")
            : (TranslationState.Done, cleaned, null);
    }

    // The newest text (message or correction) that still needs a translation into some language:
    // no row yet, or a failed row that is due (at least a minute for each attempt made) and under
    // the attempt limit.
    private static async Task<Item?> NextAsync(AppDbContext db, DateTime now, CancellationToken stop)
    {
        Item? best = null;
        foreach (var target in Languages.All)
        {
            var fresh = await db.Messages.AsNoTracking()
                .Where(m => m.Language != target
                    && !db.MessageTranslations.Any(t => t.MessageId == m.Id && t.Language == target))
                .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Sequence).ThenBy(m => m.Id)
                .Select(m => new Item(m.Id, false, target, m.CreatedAt, m.Sequence))
                .FirstOrDefaultAsync(stop);
            best = Newer(best, fresh);

            var failed = await (
                from t in db.MessageTranslations.AsNoTracking()
                join m in db.Messages.AsNoTracking() on t.MessageId equals m.Id
                where t.Language == target && t.State == TranslationState.Failed && t.Attempts < MaxAttempts
                    && t.FailureReason != CutOff && t.FailureReason != PersonLimit
                    && m.Language != target
                select new { m.Id, At = m.CreatedAt, m.Sequence, t.Attempts, t.UpdatedAt }).ToListAsync(stop);
            var due = failed.Where(f => f.UpdatedAt <= now.AddMinutes(-f.Attempts))
                .OrderByDescending(f => f.At).ThenByDescending(f => f.Sequence).ThenBy(f => f.Id)
                .FirstOrDefault();
            if (due is not null) best = Newer(best, new Item(due.Id, false, target, due.At, due.Sequence));

            // A correction is written when its reaction was last changed.
            var freshCorrection = await db.SummaryReactions.AsNoTracking()
                .Where(r => r.Correction != null && r.CorrectionLanguage != null && r.CorrectionLanguage != target
                    && db.SummaryStatements.Any(s => s.Id == r.StatementId && s.RemovedAt == null)
                    && !db.SummaryCorrectionTranslations.Any(t => t.ReactionId == r.Id && t.Language == target))
                .OrderByDescending(r => r.UpdatedAt).ThenBy(r => r.Id)
                .Select(r => new Item(r.Id, true, target, r.UpdatedAt, 0))
                .FirstOrDefaultAsync(stop);
            best = Newer(best, freshCorrection);

            var failedCorrections = await (
                from t in db.SummaryCorrectionTranslations.AsNoTracking()
                join r in db.SummaryReactions.AsNoTracking() on t.ReactionId equals r.Id
                join st in db.SummaryStatements.AsNoTracking() on r.StatementId equals st.Id
                where t.Language == target && t.State == TranslationState.Failed && t.Attempts < MaxAttempts
                    && t.FailureReason != CutOff && t.FailureReason != PersonLimit
                    && r.Correction != null && r.CorrectionLanguage != target && st.RemovedAt == null
                select new { r.Id, At = r.UpdatedAt, t.Attempts, t.UpdatedAt }).ToListAsync(stop);
            var dueCorrection = failedCorrections.Where(f => f.UpdatedAt <= now.AddMinutes(-f.Attempts))
                .OrderByDescending(f => f.At).ThenBy(f => f.Id).FirstOrDefault();
            if (dueCorrection is not null) best = Newer(best, new Item(dueCorrection.Id, true, target, dueCorrection.At, 0));
        }
        return best;
    }

    private static Item? Newer(Item? a, Item? b)
    {
        if (a is null) return b;
        if (b is null) return a;
        return (b.At, b.Sequence).CompareTo((a.At, a.Sequence)) > 0 ? b : a;
    }

    // Writes the attempt's row (a new one, or the failed one it retried). SameLanguage also
    // sets the text's language label to the target, in the same transaction; that column is
    // the only part of a message or correction this worker ever writes.
    private async Task StoreAsync(
        AppDbContext db, Item item, string translated, TranslationState state, string? text, string? failure,
        Guid? author)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await Retrying(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the row twice
            await using var tx = await db.Database.BeginTransactionAsync();
            // A correction may have been changed, relabelled or taken back while the model worked, and a
            // message may have been deleted: then this answer is for words nobody has now and nothing
            // is stored, but the call still counts toward the daily cap.
            var current = item.Correction
                ? await db.SummaryReactions.AnyAsync(r => r.Id == item.SourceId
                    && r.Correction == translated && r.CorrectionLanguage != item.Target)
                : await db.Messages.AnyAsync(m => m.Id == item.SourceId);
            if (!current)
            {
                db.TranslationSpends.Add(new TranslationSpend { Id = Guid.NewGuid(), UserId = author, Attempts = 1, At = now });
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return false;
            }
            if (item.Correction) await StoreCorrectionRowAsync(db, item, state, text, failure, now);
            else await StoreMessageRowAsync(db, item, state, text, failure, now);
            if (state == TranslationState.SameLanguage)
            {
                if (item.Correction)
                    await db.SummaryReactions.Where(r => r.Id == item.SourceId)
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.CorrectionLanguage, item.Target));
                else
                    await db.Messages.Where(m => m.Id == item.SourceId)
                        .ExecuteUpdateAsync(s => s.SetProperty(m => m.Language, item.Target));
            }
            await tx.CommitAsync();
            return true;
        });
        if (!stored) return;
        log.LogInformation("Translation of {Source} {SourceId} into {Language} finished as {State}{Reason}.",
            item.Correction ? "correction" : "message", item.SourceId, item.Target, state,
            failure is null ? "" : $" ({failure})");
    }

    private static async Task StoreMessageRowAsync(
        AppDbContext db, Item item, TranslationState state, string? text, string? failure, DateTime now)
    {
        var changed = await db.MessageTranslations
            .Where(t => t.MessageId == item.SourceId && t.Language == item.Target)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.State, state)
                .SetProperty(t => t.Text, text)
                .SetProperty(t => t.Attempts, t => t.Attempts + 1)
                .SetProperty(t => t.FailureReason, failure)
                .SetProperty(t => t.UpdatedAt, now));
        if (changed > 0) return;
        db.MessageTranslations.Add(new MessageTranslation
        {
            Id = Guid.NewGuid(), MessageId = item.SourceId, Language = item.Target, State = state,
            Text = text, Attempts = 1, FailureReason = failure, CreatedAt = now, UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    private static async Task StoreCorrectionRowAsync(
        AppDbContext db, Item item, TranslationState state, string? text, string? failure, DateTime now)
    {
        var changed = await db.SummaryCorrectionTranslations
            .Where(t => t.ReactionId == item.SourceId && t.Language == item.Target)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.State, state)
                .SetProperty(t => t.Text, text)
                .SetProperty(t => t.Attempts, t => t.Attempts + 1)
                .SetProperty(t => t.FailureReason, failure)
                .SetProperty(t => t.UpdatedAt, now));
        if (changed > 0) return;
        db.SummaryCorrectionTranslations.Add(new SummaryCorrectionTranslation
        {
            Id = Guid.NewGuid(), ReactionId = item.SourceId, Language = item.Target, State = state,
            Text = text, Attempts = 1, FailureReason = failure, CreatedAt = now, UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }
}
