using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;
using static IdeaDiscovery.Api.Tests.TranslationTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The daily limit on translations of one person's words (Ai:MaxTranslationsPerPersonPerDay), so
// one owner cannot use up the app-wide daily pool. Counted across projects; owners only.
public class TranslationPersonLimitTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);

    // Owner 1 reads English, owner 2 Turkish; a message of owner 1 is translated once (into Turkish).
    private static async Task<(WebApplicationFactory<Program> Host, Room Room)> RoomWith(
        RoomsFactory f, int personLimit, int? appLimit = null)
    {
        var host = f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Ai:MaxTranslationsPerPersonPerDay", personLimit.ToString());
            if (appLimit is { } app) b.UseSetting("Ai:MaxDraftsPerDay", app.ToString());
        });
        var r = await NewRoom(host, f);
        host.SetLanguage(r.Owner2Id, "tr");
        return (host, r);
    }

    private static async Task<ConversationsTestSupport.Message> Post(RoomsFactory f, Person who, Guid projectId, string text)
    {
        f.Tick();
        return await who.PostMessage(projectId, text);
    }

    private static MessageTranslation RowOf(WebApplicationFactory<Program> host, Guid messageId) =>
        host.Db(db => db.MessageTranslations.Single(t => t.MessageId == messageId));

    [Fact]
    public async Task An_owner_over_the_limit_gets_no_model_call_and_a_final_cap_row_and_the_read_has_no_translation()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 2);
        var fake = host.TranslationFake();

        var one = await Post(f, r.Owner1, r.ProjectId, "One.");
        var two = await Post(f, r.Owner1, r.ProjectId, "Two.");
        await WaitUntil(() => host.Translations().Count == 2, "two translations");
        var three = await Post(f, r.Owner1, r.ProjectId, "Three.");
        await WaitUntil(() => host.Translations().Count == 3, "the third row");

        Assert.Equal(2, fake.Calls.Count);
        var capped = RowOf(host, three.Id);
        Assert.Equal((TranslationState.Failed, "cap_reached", 0, null), (capped.State, capped.FailureReason, capped.Attempts, capped.Text));

        // Never retried, not even a day later.
        f.Clock.Advance(TimeSpan.FromHours(25));
        host.WakeTranslations();
        await Task.Delay(Quiet);
        Assert.Equal(2, fake.Calls.Count);
        Assert.Equal("cap_reached", RowOf(host, three.Id).FailureReason);

        var page = await r.Owner2.ReadPage(r.ProjectId, r.Number);
        Assert.Null(TranslationOf(page.Messages, three.Id));
        Assert.Equal("Three.", page.Messages.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == three.Id).GetProperty("text").GetString());
        Assert.NotNull(TranslationOf(page.Messages, one.Id) ?? TranslationOf(page.Messages, two.Id));
    }

    [Fact]
    public async Task Another_owner_is_still_translated_when_one_is_over_the_limit()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 1);
        var fake = host.TranslationFake();

        await Post(f, r.Owner1, r.ProjectId, "Mine one.");
        // The worker takes the newest message first: let it use the allowance on this one before posting the next.
        await WaitUntil(() => host.Translations().Count == 1, "the first row");
        var over = await Post(f, r.Owner1, r.ProjectId, "Mine two.");
        await WaitUntil(() => host.Translations().Count == 2, "two rows");
        var other = await Post(f, r.Owner2, r.ProjectId, "Benim mesajim.");
        await WaitUntil(() => host.Translations().Count == 3, "the other owner's row");

        Assert.Equal(2, fake.Calls.Count);
        Assert.Equal("cap_reached", RowOf(host, over.Id).FailureReason);
        Assert.Equal(TranslationState.Done, RowOf(host, other.Id).State);
    }

    [Fact]
    public async Task Burak_and_the_assistant_are_never_limited()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 1);
        var fake = host.TranslationFake();

        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++) ids.Add((await Post(f, r.Burak, r.ProjectId, $"Burak {i}.")).Id);
        // The assistant's message has no author.
        f.Tick();
        var assistant = Guid.NewGuid();
        f.WithDb(db =>
        {
            var conversation = db.Conversations.Single(c => c.ProjectId == r.ProjectId && c.Number == r.Number);
            db.Messages.Add(new Data.Message
            {
                Id = assistant, ConversationId = conversation.Id, AuthorKind = MessageAuthorKind.Assistant, AuthorId = null,
                Sequence = 1000, Text = "A question for you?", Language = "en", CreatedAt = f.Now,
            });
            return db.SaveChanges();
        });
        host.WakeTranslations();
        ids.Add(assistant);
        await WaitUntil(() => host.Translations().Count == 4, "four translations");

        Assert.Equal(4, fake.Calls.Count);
        Assert.All(ids, id => Assert.Equal(TranslationState.Done, RowOf(host, id).State));
    }

    // Seeds a correction of owner 1 with its translation row, as if it had cost `attempts` calls.
    private static void SeedCorrection(RoomsFactory f, Room r, int attempts)
    {
        f.WithDb(db =>
        {
            var statement = new SummaryStatement
            {
                Id = Guid.NewGuid(), ProjectId = r.ProjectId, Group = SummaryGroup.Early, TextEn = "S", TextTr = "S",
                Version = 1, CreatedById = r.Owner1Id, CreatedAt = f.Now, UpdatedAt = f.Now,
            };
            var reaction = new SummaryReaction
            {
                Id = Guid.NewGuid(), StatementId = statement.Id, UserId = r.Owner1Id, Kind = SummaryReactionKind.NotRight,
                Correction = "Benim sozlerim.", CorrectionLanguage = "tr", StatementVersion = 1, CreatedAt = f.Now, UpdatedAt = f.Now,
            };
            db.SummaryStatements.Add(statement);
            db.SummaryReactions.Add(reaction);
            db.SummaryCorrectionTranslations.Add(new SummaryCorrectionTranslation
            {
                Id = Guid.NewGuid(), ReactionId = reaction.Id, Language = "en", State = TranslationState.Done, Text = "My words.",
                Attempts = attempts, CreatedAt = f.Now, UpdatedAt = f.Now,
            });
            return db.SaveChanges();
        });
    }

    [Fact]
    public async Task Calls_for_a_persons_corrections_count_towards_their_limit()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 2);
        SeedCorrection(f, r, 2);

        var message = await Post(f, r.Owner1, r.ProjectId, "Over because of a correction.");
        await WaitUntil(() => host.Translations().Count == 1, "the row");

        Assert.Empty(host.TranslationFake().Calls);
        Assert.Equal("cap_reached", RowOf(host, message.Id).FailureReason);
    }

    [Fact]
    public async Task Spent_calls_count_for_the_person_whose_words_they_translated_and_not_for_others()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 2);
        f.WithDb(db =>
        {
            db.TranslationSpends.Add(new TranslationSpend { Id = Guid.NewGuid(), UserId = r.Owner2Id, Attempts = 5, At = f.Now });
            db.TranslationSpends.Add(new TranslationSpend { Id = Guid.NewGuid(), UserId = r.Owner1Id, Attempts = 1, At = f.Now });
            return db.SaveChanges();
        });

        var mine = await Post(f, r.Owner1, r.ProjectId, "Mine.");
        var theirs = await Post(f, r.Owner2, r.ProjectId, "Onlarin.");
        await WaitUntil(() => host.Translations().Count == 2, "two rows");

        // Owner 1 has 1 of 2 spent and is translated; owner 2 has 5 spent and is refused.
        Assert.Equal(TranslationState.Done, RowOf(host, mine.Id).State);
        Assert.Equal("cap_reached", RowOf(host, theirs.Id).FailureReason);
    }

    [Fact]
    public async Task Calls_spent_on_a_changed_or_taken_back_correction_count_for_the_owner_who_wrote_it()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 2);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        // Each round costs one call, and taking the reaction back deletes its row but keeps the spend.
        for (var i = 0; i < 2; i++)
        {
            f.Tick();
            await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", $"Metin {i}.");
            await WaitUntil(() => host.Db(db => db.SummaryCorrectionTranslations.Count()) == 1, "the correction's translation");
            Assert.Equal(System.Net.HttpStatusCode.OK, (await r.Owner2.Post(ReactionUrl(r.ProjectId, statement, remove: true), new { version = 1 })).StatusCode);
        }
        var spends = host.Db(db => db.TranslationSpends.ToList());
        Assert.Equal(2, spends.Count);
        Assert.All(spends, x => Assert.Equal(r.Owner2Id, x.UserId));

        var theirs = await Post(f, r.Owner2, r.ProjectId, "Benim mesajim.");
        var mine = await Post(f, r.Owner1, r.ProjectId, "My message.");
        await WaitUntil(() => host.Translations().Count == 2, "two rows");

        Assert.Equal("cap_reached", RowOf(host, theirs.Id).FailureReason);
        Assert.Equal(TranslationState.Done, RowOf(host, mine.Id).State);
    }

    [Fact]
    public async Task A_failed_row_switched_to_cap_reached_keeps_its_attempts_and_its_time()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 1);
        var fake = host.TranslationFake();
        fake.Respond((_, _) => Task.FromException<string>(new LeadModelException("error")));

        var message = await Post(f, r.Owner1, r.ProjectId, "Fails once.");
        await WaitUntil(() => host.Translations().Count == 1, "the failed attempt");
        var before = RowOf(host, message.Id);

        f.Clock.Advance(TimeSpan.FromMinutes(5)); // the retry is due, but the person has used their one call
        host.WakeTranslations();
        await WaitUntil(() => RowOf(host, message.Id).FailureReason == "cap_reached", "the cap row");

        var after = RowOf(host, message.Id);
        Assert.Equal((1, before.UpdatedAt), (after.Attempts, after.UpdatedAt));
        Assert.Single(fake.Calls);
    }

    [Fact]
    public async Task Calls_made_more_than_a_day_ago_do_not_count_towards_the_limit()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 1);
        var fake = host.TranslationFake();

        await Post(f, r.Owner1, r.ProjectId, "Yesterday.");
        await WaitUntil(() => fake.Calls.Count == 1, "the first call");
        f.Clock.Advance(TimeSpan.FromHours(25));
        var today = await Post(f, r.Owner1, r.ProjectId, "Today.");
        await WaitUntil(() => host.Translations().Count == 2, "the second row");

        Assert.Equal(2, fake.Calls.Count);
        Assert.Equal(TranslationState.Done, RowOf(host, today.Id).State);
    }

    [Fact]
    public async Task Rows_refused_for_the_person_limit_add_nothing_to_the_apps_daily_cap()
    {
        using var f = new RoomsFactory();
        var (host, r) = await RoomWith(f, 1, appLimit: 3);
        var fake = host.TranslationFake();

        await Post(f, r.Owner1, r.ProjectId, "One.");
        await Post(f, r.Owner1, r.ProjectId, "Two.");
        await Post(f, r.Owner1, r.ProjectId, "Three.");
        await WaitUntil(() => host.Translations().Count == 3, "three rows");
        Assert.Single(fake.Calls);

        // Two refused rows would have used the app's cap of three, if they counted.
        await Post(f, r.Burak, r.ProjectId, "Burak one.");
        await Post(f, r.Burak, r.ProjectId, "Burak two.");
        await WaitUntil(() => fake.Calls.Count == 3, "both of Burak's calls");
        await Post(f, r.Burak, r.ProjectId, "Burak three.");
        await Task.Delay(Quiet);
        Assert.Equal(3, fake.Calls.Count); // the app's cap of three is now truly reached
    }

    // ---- The setting ----

    private static IHostEnvironment Env() => new HostingEnvironment { EnvironmentName = "Development", ContentRootPath = Path.GetTempPath() };

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();

    [Fact]
    public void The_limits_default_to_fifty_and_set_values_are_read()
    {
        var problems = new StartupProblems();
        var defaults = AiSettings.Read(Config(), Env(), problems)!;
        Assert.Equal(50, defaults.MaxTranslationsPerPersonPerDay);
        Assert.Equal(50, defaults.MaxLeadCallsPerPersonPerDay);
        var set = AiSettings.Read(Config(("Ai:MaxTranslationsPerPersonPerDay", "7"), ("Ai:MaxLeadCallsPerPersonPerDay", "9")), Env(), problems)!;
        Assert.Equal((7, 9), (set.MaxTranslationsPerPersonPerDay, set.MaxLeadCallsPerPersonPerDay));
        Assert.Empty(problems.All);
    }

    [Theory]
    [InlineData("Ai:MaxTranslationsPerPersonPerDay", "0")]
    [InlineData("Ai:MaxTranslationsPerPersonPerDay", "-2")]
    [InlineData("Ai:MaxTranslationsPerPersonPerDay", "often")]
    [InlineData("Ai:MaxLeadCallsPerPersonPerDay", "0")]
    [InlineData("Ai:MaxLeadCallsPerPersonPerDay", "-2")]
    [InlineData("Ai:MaxLeadCallsPerPersonPerDay", "often")]
    public void A_daily_person_limit_that_is_not_a_whole_number_above_zero_is_a_startup_problem(string key, string value)
    {
        var problems = new StartupProblems();

        Assert.Null(AiSettings.Read(Config((key, value)), Env(), problems));

        var problem = Assert.Single(problems.All);
        Assert.Contains(key, problem);
        Assert.DoesNotContain(value, problem);
    }
}
