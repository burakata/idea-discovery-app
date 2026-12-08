using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Translations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;
using static IdeaDiscovery.Api.Tests.TranslationTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Owners' corrections on the shared summary are translated in the background like messages
// (PRD R10): the summary read carries the translation for the reader's language, and a
// translation never outlives the words it translates.
public class SummaryTranslationTests
{
    // How long a test waits to see that nothing more happens.
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);

    // Owner 1 reads English, owner 2 Turkish.
    private static async Task<Room> TwoLanguageRoom(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, RoomsFactory f)
    {
        var r = await NewRoom(host, f);
        host.SetLanguage(r.Owner2Id, "tr");
        return r;
    }

    private static List<SummaryCorrectionTranslation> Rows(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host) =>
        host.Db(db => db.SummaryCorrectionTranslations.AsNoTracking()
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Language).ToList());

    // The correction of a person's reaction as the summary shows it: (text, language, translation).
    private static async Task<(string Text, string Language, string? Translation)> CorrectionSeenBy(
        Person reader, Guid projectId, Guid statementId, Guid reactorId)
    {
        var statement = await reader.StatementOf(projectId, statementId);
        var reaction = statement.Reactions().Single(x => x.GetProperty("personId").GetGuid() == reactorId);
        var correction = reaction.GetProperty("correction");
        var translation = correction.GetProperty("translation");
        return (correction.GetProperty("text").GetString()!, correction.GetProperty("language").GetString()!,
            translation.ValueKind == JsonValueKind.Null ? null : translation.GetString());
    }

    [Fact]
    public async Task A_Turkish_correction_is_translated_for_an_English_reader_and_a_Turkish_reader_gets_none()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        fake.Respond("Also by phone and email.");
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Telefon ve e-postayla da geliyor.");
        await WaitUntil(() => Rows(f).Count == 1, "the correction's translation");

        var row = Rows(f).Single();
        Assert.Equal(("en", TranslationState.Done, "Also by phone and email."), (row.Language, row.State, row.Text));
        var call = Assert.Single(fake.Calls);
        Assert.Equal("en", call.Target);
        Assert.Equal("Telefon ve e-postayla da geliyor.", call.Text);

        var english = await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner2Id);
        Assert.Equal(("Telefon ve e-postayla da geliyor.", "tr", "Also by phone and email."), english);
        var turkish = await CorrectionSeenBy(r.Owner2, r.ProjectId, statement, r.Owner2Id);
        Assert.Null(turkish.Translation);
        var burak = await CorrectionSeenBy(r.Burak, r.ProjectId, statement, r.Owner2Id);
        Assert.Equal("Also by phone and email.", burak.Translation); // Burak reads English
        await Task.Delay(Quiet);
        Assert.Single(fake.Calls);
    }

    [Fact]
    public async Task A_translation_is_not_shown_to_a_person_outside_the_project()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Telefon ve e-postayla da geliyor.");
        await WaitUntil(() => Rows(f).Count == 1, "the correction's translation");

        var outsider = await f.SignedIn(f.SeedOwner("outsider@example.com", "Outsider"));
        var response = await outsider.Http.GetAsync(SummaryUrl(r.ProjectId));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("e-postayla", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_changed_correction_loses_its_translation_and_gets_a_new_one()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        fake.Respond("First translation.");
        fake.Respond("Second translation.");
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Birinci metin.");
        await WaitUntil(() => Rows(f).Count == 1, "the first translation");
        Assert.Equal("First translation.", (await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner2Id)).Translation);

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Ikinci metin.");
        // The old row went with the old words, so the new words are translated afresh.
        await WaitUntil(() => Rows(f) is [{ Text: "Second translation." }], "the new translation");
        Assert.Equal(["Birinci metin.", "Ikinci metin."], fake.Calls.Select(c => c.Text));
        var seen = await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner2Id);
        Assert.Equal(("Ikinci metin.", "Second translation."), (seen.Text, seen.Translation));
    }

    [Fact]
    public async Task A_stale_translation_is_never_stored_when_the_correction_changes_while_the_model_works()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        fake.Respond(async (_, _) => { started.SetResult(); await release.Task; return "Old translation."; });
        fake.Respond("New translation.");
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Eski metin.");
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Yeni metin.");
        release.SetResult();

        await WaitUntil(() => Rows(f) is [{ Text: "New translation." }], "only the new translation");
        await Task.Delay(Quiet);
        Assert.Equal("New translation.", Assert.Single(Rows(f)).Text);
    }

    [Theory]
    [InlineData("right")]
    [InlineData("taken back")]
    public async Task Switching_to_Right_or_taking_the_reaction_back_removes_the_translations(string how)
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Birinci metin.");
        await WaitUntil(() => Rows(f).Count == 1, "the translation");

        if (how == "right") await r.Owner2.ReactOk(r.ProjectId, statement, "right");
        else Assert.Equal(System.Net.HttpStatusCode.OK, (await r.Owner2.Post(ReactionUrl(r.ProjectId, statement, remove: true))).StatusCode);

        Assert.Empty(Rows(f));
        await Task.Delay(Quiet);
        Assert.Empty(Rows(f));
        Assert.Single(fake.Calls); // nothing is translated for words that are gone
    }

    [Fact]
    public async Task A_correction_the_model_says_is_already_in_the_other_language_is_relabelled_and_translated_back()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        fake.Respond("SAME_LANGUAGE");
        fake.Respond("Orders also come by email.");
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        // Turkish words sent from an English-labelled account.
        await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "Siparisler e-postayla da gelir.");
        await WaitUntil(() => Rows(f).Count == 2, "both rows");

        Assert.Equal(["tr", "en"], fake.Calls.Select(c => c.Target));
        Assert.Equal(TranslationState.SameLanguage, Rows(f).Single(t => t.Language == "tr").State);
        var english = await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner1Id);
        Assert.Equal(("Siparisler e-postayla da gelir.", "tr", "Orders also come by email."), english);
        var turkish = await CorrectionSeenBy(r.Owner2, r.ProjectId, statement, r.Owner1Id);
        Assert.Equal(("Siparisler e-postayla da gelir.", "tr", null), turkish);
        await Task.Delay(Quiet);
        Assert.Equal(2, fake.Calls.Count);
    }

    [Fact]
    public async Task A_failed_correction_translation_is_retried_after_a_pause_and_is_not_shown_meanwhile()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        fake.Respond((_, _) => Task.FromException<string>(new LeadModelException("rate_limited")));
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Birinci metin.");
        await WaitUntil(() => Rows(f).Count == 1, "the first attempt");

        var row = Rows(f).Single();
        Assert.Equal((TranslationState.Failed, 1, "rate_limited"), (row.State, row.Attempts, row.FailureReason));
        Assert.Null((await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner2Id)).Translation);

        f.Clock.Advance(TimeSpan.FromSeconds(59));
        f.WakeTranslations();
        await Task.Delay(Quiet);
        Assert.Single(fake.Calls); // not sooner than a minute

        f.Clock.Advance(TimeSpan.FromSeconds(2));
        f.WakeTranslations();
        await WaitUntil(() => Rows(f).Single().State == TranslationState.Done, "the second attempt");
        Assert.Equal(2, Rows(f).Single().Attempts);
        Assert.Equal("[en] Birinci metin.", (await CorrectionSeenBy(r.Owner1, r.ProjectId, statement, r.Owner2Id)).Translation);
    }

    [Fact]
    public async Task A_correction_that_keeps_failing_stops_after_three_attempts()
    {
        using var f = new RoomsFactory();
        var r = await TwoLanguageRoom(f, f);
        var fake = f.TranslationFake();
        for (var i = 0; i < 4; i++) fake.Respond((_, _) => Task.FromException<string>(new LeadModelException("refusal")));
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Birinci metin.");
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await WaitUntil(() => Rows(f) is [{ } x] && x.Attempts == attempt, $"attempt {attempt}");
            f.Clock.Advance(TimeSpan.FromHours(1));
            f.WakeTranslations();
        }
        await Task.Delay(Quiet);
        Assert.Equal(3, fake.Calls.Count);
        Assert.Equal(TranslationState.Failed, Rows(f).Single().State);
    }

    [Fact]
    public async Task The_daily_cap_counts_messages_and_corrections_together()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerDay", "2"));
        var r = await TwoLanguageRoom(host, f);
        var fake = host.TranslationFake();
        var first = (await r.Burak.AddStatement(r.ProjectId)).Id();
        var second = (await r.Burak.AddStatement(r.ProjectId, en: "Deliveries are weekly.", tr: "Teslimatlar haftalik.")).Id();

        f.Tick();
        await r.Burak.PostMessage(r.ProjectId, "One.");
        await WaitUntil(() => fake.Calls.Count == 1, "the message's translation");
        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, first, "notRight", "Birinci metin.");
        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, second, "notRight", "Ikinci metin.");
        await WaitUntil(() => fake.Calls.Count == 2, "one correction's translation");
        await Task.Delay(Quiet);

        // Two attempts are the cap, whichever kind of text they were for.
        Assert.Equal(2, fake.Calls.Count);
        Assert.Single(Rows(host));
        Assert.Single(host.Translations());

        f.Clock.Advance(TimeSpan.FromHours(25));
        host.WakeTranslations();
        await WaitUntil(() => fake.Calls.Count == 3, "the third translation after the day");
        Assert.Equal(2, Rows(host).Count);
    }
}
