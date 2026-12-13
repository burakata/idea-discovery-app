using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The shared summary's API: who may read and change it, the reaction rules, versions,
// removal and the audit rows.
public class SummaryTests
{
    private sealed record Room(RoomsFactory F, Person Burak, Guid ProjectId, Guid Id1, Guid Id2, Person Owner1, Person Owner2);

    // A second room in the same factory needs its own tag: e-mail addresses are unique.
    private static async Task<Room> NewRoom(RoomsFactory f, string tag = "")
    {
        var burak = await f.ConsultantSignedIn();
        var projectId = await burak.CreateProject();
        var o1 = f.SeedOwner($"one{tag}@example.com", "Ayse Owner");
        var o2 = f.SeedOwner($"two{tag}@example.com", "Mehmet Owner");
        f.AddOwnerMember(projectId, o1);
        f.AddOwnerMember(projectId, o2);
        return new Room(f, burak, projectId, o1, o2, await f.SignedIn(o1), await f.SignedIn(o2));
    }

    private static async Task<HttpStatusCode> Status(Task<HttpResponseMessage> response) => (await response).StatusCode;

    private static async Task<string> Code(Person p, Task<HttpResponseMessage> response) =>
        await p.ErrorCode(await response);

    // ---- Access ----

    [Fact]
    public async Task A_person_who_is_no_member_is_refused_on_every_endpoint()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        var outsider = await f.SignedIn(f.SeedOwner("outsider@example.com", "Outsider"));
        var p = r.ProjectId;

        Assert.Equal(HttpStatusCode.NotFound, (await outsider.Http.GetAsync(SummaryUrl(p))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await Status(outsider.React(p, statement, "right")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(outsider.Post(ReactionUrl(p, statement, remove: true), new { version = 1 })));
        // The consultant group refuses an owner who is no member before it looks at the project.
        Assert.Equal(HttpStatusCode.Forbidden,
            await Status(outsider.Post(ConsultantSummaryUrl(p), new { group = "early", text = Texts(), source = "discussion" })));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(outsider.Post(ConsultantSummaryUrl(p, statement, "confirm"))));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(outsider.Edit(p, statement, "x", "y")));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(outsider.Post(ConsultantSummaryUrl(p, statement, "remove"))));

        var untouched = await r.Burak.StatementOf(p, statement);
        Assert.Equal("early", untouched.Group());
        Assert.Empty(untouched.Reactions());
    }

    [Fact]
    public async Task A_member_of_one_project_cannot_reach_another_project_s_statement_through_their_own_url()
    {
        using var f = new RoomsFactory();
        var a = await NewRoom(f);
        var b = await NewRoom(f, "b"); // the same factory: a second project with its own owners
        var statementOfB = (await b.Burak.AddStatement(b.ProjectId)).Id();

        // An owner of A, and Burak himself, through A's URL with B's statement id.
        Assert.Equal(HttpStatusCode.NotFound, await Status(a.Owner1.React(a.ProjectId, statementOfB, "right")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(a.Owner1.Post(ReactionUrl(a.ProjectId, statementOfB, remove: true), new { version = 1 })));
        Assert.Equal(HttpStatusCode.NotFound, await Status(a.Burak.Post(ConsultantSummaryUrl(a.ProjectId, statementOfB, "confirm"))));
        Assert.Equal(HttpStatusCode.NotFound, await Status(a.Burak.Edit(a.ProjectId, statementOfB, "x", "y")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(a.Burak.Post(ConsultantSummaryUrl(a.ProjectId, statementOfB, "remove"))));
        // And A's own summary does not list it, nor can A's owner read B's.
        Assert.Empty(await a.Owner1.Summary(a.ProjectId));
        Assert.Equal(HttpStatusCode.NotFound, (await a.Owner1.Http.GetAsync(SummaryUrl(b.ProjectId))).StatusCode);

        var untouched = await b.Burak.StatementOf(b.ProjectId, statementOfB);
        Assert.Equal("early", untouched.Group());
        Assert.Empty(untouched.Reactions());
        Assert.Equal("Orders arrive by phone.", untouched.TextEn());
    }

    [Fact]
    public async Task An_owner_is_refused_everything_only_Burak_may_do()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        var p = r.ProjectId;

        Assert.Equal(HttpStatusCode.Forbidden,
            await Status(r.Owner1.Post(ConsultantSummaryUrl(p), new { group = "confirmed", text = Texts(), source = "discussion" })));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(r.Owner1.Post(ConsultantSummaryUrl(p, statement, "confirm"))));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(r.Owner1.Edit(p, statement, "Changed", "Degisti")));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(r.Owner1.Post(ConsultantSummaryUrl(p, statement, "remove"))));

        var untouched = await r.Owner1.StatementOf(p, statement);
        Assert.Equal("early", untouched.Group());
        Assert.Equal("Orders arrive by phone.", untouched.TextEn());
        Assert.Equal(1, untouched.GetProperty("version").GetInt32());
        Assert.Single(await r.Owner1.Summary(p));
        Assert.Empty(f.Audit(p, "summary_statement_confirmed"));
        Assert.Empty(f.Audit(p, "summary_statement_removed"));
    }

    [Fact]
    public async Task Burak_cannot_react()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        var react = await r.Burak.React(r.ProjectId, statement, "right");
        Assert.Equal(HttpStatusCode.Forbidden, react.StatusCode);
        Assert.Equal("consultant_cannot_react", await r.Burak.ErrorCode(react));
        var remove = await r.Burak.Post(ReactionUrl(r.ProjectId, statement, remove: true), new { version = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, remove.StatusCode);
        Assert.Equal("consultant_cannot_react", await r.Burak.ErrorCode(remove));
        Assert.Empty((await r.Burak.StatementOf(r.ProjectId, statement)).Reactions());
    }

    // ---- Reactions ----

    [Fact]
    public async Task Two_owners_react_differently_and_both_show_with_their_names_never_merged()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        await r.Owner1.ReactOk(r.ProjectId, statement, "right");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var shown = await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "It is by email, not phone.");

        // The reply is the statement as the read shows it.
        Assert.Equal(shown.GetRawText(), (await r.Owner1.StatementOf(r.ProjectId, statement)).GetRawText());
        var reactions = shown.Reactions();
        Assert.Equal(2, reactions.Count);
        var first = reactions[0];
        Assert.Equal(r.Id1, first.GetProperty("personId").GetGuid());
        Assert.Equal("Ayse Owner", first.GetProperty("name").GetString());
        Assert.Equal("right", first.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("correction").ValueKind);
        Assert.False(first.GetProperty("left").GetBoolean());
        var second = reactions[1];
        Assert.Equal(r.Id2, second.GetProperty("personId").GetGuid());
        Assert.Equal("Mehmet Owner", second.GetProperty("name").GetString());
        Assert.Equal("notRight", second.GetProperty("kind").GetString());
        Assert.Equal("It is by email, not phone.", second.GetProperty("correction").GetProperty("text").GetString());
        Assert.Equal("en", second.GetProperty("correction").GetProperty("language").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("earlierText").ValueKind);
    }

    [Fact]
    public async Task Reacting_again_replaces_the_one_reaction_and_removing_it_is_idempotent()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "Wrong.");
        var changed = await r.Owner1.ReactOk(r.ProjectId, statement, "right");
        var only = Assert.Single(changed.Reactions());
        Assert.Equal("right", only.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, only.GetProperty("correction").ValueKind); // the old correction is gone

        var removeUrl = ReactionUrl(r.ProjectId, statement, remove: true);
        Assert.Empty((await r.Owner1.Json(await r.Owner1.Post(removeUrl, new { version = 1 }))).Reactions());
        Assert.Equal(HttpStatusCode.OK, await Status(r.Owner1.Post(removeUrl, new { version = 1 }))); // again: still fine
        Assert.Empty((await r.Owner1.StatementOf(r.ProjectId, statement)).Reactions());
        Assert.Equal(1, f.WithDb(db => db.SummaryStatements.Count()));
    }

    [Fact]
    public async Task The_correction_is_stored_in_the_authors_language()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        f.WithDb(db => { db.Users.Single(u => u.Id == r.Id1).UiLanguage = "tr"; db.SaveChanges(); return 0; });
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        var shown = await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "Bu dogru degil.");
        Assert.Equal("tr", Assert.Single(shown.Reactions()).GetProperty("correction").GetProperty("language").GetString());
    }

    [Fact]
    public async Task Confirming_keeps_the_reactions_and_corrections_and_freezes_them()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        await r.Owner1.ReactOk(r.ProjectId, statement, "right");
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Mostly right.");

        var confirmed = await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"));
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var shown = await r.Owner1.StatementOf(r.ProjectId, statement);
        Assert.Equal("confirmed", shown.Group());
        Assert.Equal(f.Now, shown.GetProperty("confirmedAt").GetDateTime().ToUniversalTime());
        Assert.Equal(f.WithDb(db => db.Users.Single(u => u.Id == f.ConsultantId()).DisplayName), shown.GetProperty("confirmedByName").GetString());
        var reactions = shown.Reactions();
        Assert.Equal(2, reactions.Count);
        Assert.Equal("Mostly right.", reactions.Single(x => x.GetProperty("personId").GetGuid() == r.Id2)
            .GetProperty("correction").GetProperty("text").GetString());

        // Frozen: neither a new reaction, a change nor a removal.
        Assert.Equal("not_early", await Code(r.Owner1, r.Owner1.React(r.ProjectId, statement, "notRight")));
        Assert.Equal(HttpStatusCode.Conflict, await Status(r.Owner1.React(r.ProjectId, statement, "notRight")));
        Assert.Equal("not_early", await Code(r.Owner2, r.Owner2.Post(ReactionUrl(r.ProjectId, statement, remove: true), new { version = 1 })));
        Assert.Equal(2, (await r.Owner1.StatementOf(r.ProjectId, statement)).Reactions().Count);
        Assert.Equal("right", (await r.Owner1.StatementOf(r.ProjectId, statement)).Reactions().Single(x => x.GetProperty("personId").GetGuid() == r.Id1).GetProperty("kind").GetString());

        // Confirming a confirmed statement is refused too.
        Assert.Equal(HttpStatusCode.Conflict, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"))));
    }

    [Fact]
    public async Task Only_an_early_interpretation_takes_reactions_or_can_be_confirmed()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var open = (await r.Burak.AddStatement(r.ProjectId, group: "open", en: "Who pays?", tr: "Kim oder?")).Id();

        Assert.Equal("not_early", await Code(r.Owner1, r.Owner1.React(r.ProjectId, open, "right")));
        Assert.Equal("not_early", await Code(r.Owner1, r.Owner1.Post(ReactionUrl(r.ProjectId, open, remove: true), new { version = 1 })));
        Assert.Equal("not_early", await Code(r.Burak, r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, open, "confirm"))));
        var shown = await r.Owner1.StatementOf(r.ProjectId, open);
        Assert.Equal("open", shown.Group());
        Assert.Empty(shown.Reactions());
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("confirmedAt").ValueKind);
    }

    [Fact]
    public async Task A_removed_member_s_reaction_stays_marked_left_and_they_can_no_longer_react()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "Wrong.");
        await r.Owner2.ReactOk(r.ProjectId, statement, "right");

        f.WithDb(db =>
        {
            db.ProjectMembers.Remove(db.ProjectMembers.Single(m => m.ProjectId == r.ProjectId && m.UserId == r.Id1));
            db.SaveChanges();
            return 0;
        });

        var reactions = (await r.Burak.StatementOf(r.ProjectId, statement)).Reactions();
        Assert.Equal(2, reactions.Count);
        var gone = reactions.Single(x => x.GetProperty("personId").GetGuid() == r.Id1);
        Assert.True(gone.GetProperty("left").GetBoolean());
        Assert.Equal("Wrong.", gone.GetProperty("correction").GetProperty("text").GetString());
        Assert.False(reactions.Single(x => x.GetProperty("personId").GetGuid() == r.Id2).GetProperty("left").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Owner1.React(r.ProjectId, statement, "right")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Owner1.Post(ReactionUrl(r.ProjectId, statement, remove: true), new { version = 1 })));
        Assert.Equal("notRight", (await r.Burak.StatementOf(r.ProjectId, statement)).Reactions()
            .Single(x => x.GetProperty("personId").GetGuid() == r.Id1).GetProperty("kind").GetString());
    }

    // ---- Edit and versions ----

    [Fact]
    public async Task An_owner_cannot_answer_or_take_back_an_answer_against_unseen_wording()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        var seen = await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "Only on weekdays.");
        var version = seen.GetProperty("version").GetInt32();
        Assert.Equal(HttpStatusCode.OK, await Status(r.Burak.Edit(r.ProjectId, statement,
            "Orders never arrive by phone.", "Siparisler telefonla gelmez.")));

        var answer = ReactionUrl(r.ProjectId, statement);
        var remove = ReactionUrl(r.ProjectId, statement, remove: true);
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.Post(answer, new { kind = "right" })));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.Post(remove)));
        foreach (var response in new[]
        {
            await r.Owner1.React(r.ProjectId, statement, "right", version: version),
            await r.Owner1.React(r.ProjectId, statement, "notRight", "Only on Sundays.", version),
            await r.Owner1.Post(remove, new { version }),
        })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("statement_changed", await r.Owner1.ErrorCode(response));
        }
        var current = await r.Owner1.StatementOf(r.ProjectId, statement);
        var kept = Assert.Single(current.Reactions());
        Assert.Equal("Only on weekdays.", kept.GetProperty("correction").GetProperty("text").GetString());
        Assert.Equal(seen.TextEn(), kept.GetProperty("earlierText").GetProperty("en").GetString());

        var updated = await r.Owner1.ReactOk(r.ProjectId, statement, "right", version: current.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, Assert.Single(updated.Reactions()).GetProperty("earlierText").ValueKind);
    }

    [Fact]
    public async Task A_change_of_wording_adds_a_version_keeps_the_reactions_and_shows_the_earlier_text()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        await r.Owner1.ReactOk(r.ProjectId, statement, "right");

        f.Clock.Advance(TimeSpan.FromSeconds(5));
        var edit = await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone or email.", "Siparisler telefon veya e-postayla gelir.");
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        var shown = await r.Owner2.StatementOf(r.ProjectId, statement);
        Assert.Equal(2, shown.GetProperty("version").GetInt32());
        Assert.Equal("Orders arrive by phone or email.", shown.TextEn());
        Assert.Equal("Siparisler telefon veya e-postayla gelir.", shown.GetProperty("text").GetProperty("tr").GetString());
        var earlier = Assert.Single(shown.Reactions()).GetProperty("earlierText");
        Assert.Equal("Orders arrive by phone.", earlier.GetProperty("en").GetString());
        Assert.Equal("Siparisler telefonla gelir.", earlier.GetProperty("tr").GetString());
        Assert.Equal(["Orders arrive by phone.", "Orders arrive by phone or email."],
            f.WithDb(db => db.SummaryStatementVersions.Where(v => v.StatementId == statement)
                .OrderBy(v => v.Version).Select(v => v.TextEn).ToList()));

        // A reaction made now is about the current wording.
        var again = await r.Owner2.ReactOk(r.ProjectId, statement, "right", version: 2);
        Assert.Equal(JsonValueKind.Null,
            again.Reactions().Single(x => x.GetProperty("personId").GetGuid() == r.Id2).GetProperty("earlierText").ValueKind);
        Assert.Equal(JsonValueKind.Object,
            again.Reactions().Single(x => x.GetProperty("personId").GetGuid() == r.Id1).GetProperty("earlierText").ValueKind);
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_adds_no_version_and_no_audit_row()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        var before = await r.Burak.StatementOf(r.ProjectId, statement);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK,
            await Status(r.Burak.Edit(r.ProjectId, statement, "  Orders arrive by phone.  ", "Siparisler telefonla gelir.", group: "early", source: "discussion")));

        var after = await r.Burak.StatementOf(r.ProjectId, statement);
        Assert.Equal(before.GetRawText(), after.GetRawText());
        Assert.Equal(1, f.WithDb(db => db.SummaryStatementVersions.Count(v => v.StatementId == statement)));
        Assert.Empty(f.Audit(r.ProjectId, "summary_statement_edited"));
    }

    [Fact]
    public async Task Early_and_open_swap_but_confirmed_stays_confirmed()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        const string en = "Orders arrive by phone.", tr = "Siparisler telefonla gelir.";

        Assert.Equal("open", (await r.Burak.Json(await r.Burak.Edit(r.ProjectId, statement, en, tr, group: "open"))).Group());
        Assert.Equal("early", (await r.Burak.Json(await r.Burak.Edit(r.ProjectId, statement, en, tr, group: "early"))).Group());
        Assert.Equal(1, (await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("version").GetInt32()); // no new wording

        Assert.Equal(HttpStatusCode.OK, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"))));
        // Editing the wording of a confirmed statement keeps it confirmed; asking for another group is refused.
        var reworded = await r.Burak.Json(await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone daily.", tr));
        Assert.Equal("confirmed", reworded.Group());
        Assert.Equal(2, reworded.GetProperty("version").GetInt32());
        foreach (var group in new[] { "open", "early", "confirmed" })
            Assert.Equal("cannot_change_group", await Code(r.Burak, r.Burak.Edit(r.ProjectId, statement, en, tr, group: group)));
        Assert.Equal("confirmed", (await r.Burak.StatementOf(r.ProjectId, statement)).Group());

        // Nothing is moved to Confirmed by an edit of an early one either.
        var other = (await r.Burak.AddStatement(r.ProjectId)).Id();
        Assert.Equal("cannot_change_group", await Code(r.Burak, r.Burak.Edit(r.ProjectId, other, en, tr, group: "confirmed")));
        Assert.Equal("early", (await r.Burak.StatementOf(r.ProjectId, other)).Group());
    }

    [Fact]
    public async Task A_speaker_who_has_left_does_not_block_later_edits_but_cannot_be_newly_named()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId, saidBy: [r.Id1, r.Id2])).Id();
        f.WithDb(db => { db.ProjectMembers.Remove(db.ProjectMembers.Single(m => m.ProjectId == r.ProjectId && m.UserId == r.Id1)); db.SaveChanges(); return 0; });

        // Keeping the one who left, and a change of wording, still works.
        var kept = await r.Burak.Edit(r.ProjectId, statement, "Reworded.", "Yeniden.", saidBy: [r.Id1, r.Id2]);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        Assert.Equal(2, (await r.Burak.Json(kept)).GetProperty("saidBy").GetArrayLength());
        // Dropping them works; naming them again is refused.
        Assert.Equal(HttpStatusCode.OK, await Status(r.Burak.Edit(r.ProjectId, statement, "Reworded.", "Yeniden.", saidBy: [r.Id2])));
        Assert.Equal("unknown_speaker", await Code(r.Burak, r.Burak.Edit(r.ProjectId, statement, "Reworded.", "Yeniden.", saidBy: [r.Id1, r.Id2])));
        Assert.Equal(r.Id2, Assert.Single((await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("saidBy").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Rewording_a_confirmed_statement_records_Burak_s_new_confirmation()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"));
        var firstAt = (await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("confirmedAt").GetDateTime();

        f.Clock.Advance(TimeSpan.FromHours(1));
        await r.Burak.Edit(r.ProjectId, statement, "Reworded.", "Yeniden.");
        var shown = await r.Burak.StatementOf(r.ProjectId, statement);
        Assert.Equal("confirmed", shown.Group());
        Assert.Equal(f.Now, shown.GetProperty("confirmedAt").GetDateTime().ToUniversalTime());
        Assert.NotEqual(firstAt, shown.GetProperty("confirmedAt").GetDateTime());
        Assert.Equal(f.ConsultantId(), f.WithDb(db => db.SummaryStatements.Single(x => x.Id == statement).ConfirmedById));

        // A change that is not of wording (same text) leaves the confirmation alone.
        f.Clock.Advance(TimeSpan.FromHours(1));
        await r.Burak.Edit(r.ProjectId, statement, "Reworded.", "Yeniden.");
        Assert.Equal(f.Now.AddHours(-1), (await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("confirmedAt").GetDateTime().ToUniversalTime());
    }

    // ---- Remove and audit ----

    [Fact]
    public async Task A_removed_statement_is_hidden_but_its_rows_and_versions_stay_and_an_audit_row_is_written()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();
        var kept = (await r.Burak.AddStatement(r.ProjectId, en: "Another.", tr: "Baska.")).Id();
        await r.Owner1.ReactOk(r.ProjectId, statement, "right");

        Assert.Equal(HttpStatusCode.NoContent, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "remove"))));

        foreach (var reader in new[] { r.Burak, r.Owner1 })
            Assert.Equal(kept, Assert.Single(await reader.Summary(r.ProjectId)).Id());
        // Gone for everything: reacting, confirming, editing, removing again.
        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Owner1.React(r.ProjectId, statement, "right")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"))));
        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Burak.Edit(r.ProjectId, statement, "x", "y")));
        Assert.Equal(HttpStatusCode.NotFound, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "remove"))));

        var burakId = f.ConsultantId();
        f.WithDb(db =>
        {
            var row = db.SummaryStatements.Single(s => s.Id == statement);
            Assert.Equal(burakId, row.RemovedById);
            Assert.Equal(f.Now, row.RemovedAt);
            Assert.Equal("Orders arrive by phone.", row.TextEn);
            Assert.Equal(1, db.SummaryStatementVersions.Count(v => v.StatementId == statement));
            Assert.Equal(1, db.SummaryReactions.Count(x => x.StatementId == statement));
            return 0;
        });
        Assert.Contains(f.Audit(r.ProjectId), a => a is ("summary_statement_removed", { } d) && d.StartsWith($"statement:{statement}"));
    }

    [Fact]
    public async Task Add_confirm_and_edit_each_write_an_audit_row_without_the_statement_text()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId, en: "Secret wording one.", tr: "Gizli soz bir.")).Id();
        await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"));
        await r.Burak.Edit(r.ProjectId, statement, "Secret wording two.", "Gizli soz iki.");

        var audit = f.Audit(r.ProjectId);
        Assert.Equal(
            new[] { "summary_statement_added", "summary_statement_confirmed", "summary_statement_edited" },
            audit.Select(a => a.Action).Order());
        Assert.Equal($"statement:{statement} version:1", audit.Single(a => a.Action == "summary_statement_added").Details);
        Assert.Equal($"statement:{statement} version:1", audit.Single(a => a.Action == "summary_statement_confirmed").Details);
        Assert.Equal($"statement:{statement} version:2", audit.Single(a => a.Action == "summary_statement_edited").Details);
        Assert.DoesNotContain(audit, a => a.Details!.Contains("Secret") || a.Details.Contains("Gizli"));
        var burakId = f.ConsultantId();
        Assert.All(f.WithDb(db => db.AuditEvents.Where(a => a.Action.StartsWith("summary_")).ToList()),
            a => Assert.Equal(burakId, a.ActorUserId));
    }

    // ---- Add: speakers, conversation link, validation ----

    [Fact]
    public async Task Said_by_must_be_owners_of_this_project()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var other = await NewRoom(f, "x"); // owners of another project

        var added = await r.Burak.AddStatement(r.ProjectId, saidBy: [r.Id1, r.Id1]);
        var said = Assert.Single(added.GetProperty("saidBy").EnumerateArray());
        Assert.Equal(r.Id1, said.GetProperty("id").GetGuid());
        Assert.Equal("Ayse Owner", said.GetProperty("name").GetString());
        Assert.False(said.GetProperty("left").GetBoolean());

        foreach (var stranger in new[] { other.Id1, Guid.NewGuid(), f.ConsultantId() })
        {
            var response = await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId),
                new { group = "early", text = Texts(), source = "discussion", saidBy = new[] { r.Id2, stranger } });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("unknown_speaker", await r.Burak.ErrorCode(response));
        }
        // The same on edit, and nothing changed by the refused ones.
        var statement = added.Id();
        var edit = await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone.", "Siparisler telefonla gelir.", saidBy: [other.Id1]);
        Assert.Equal("unknown_speaker", await r.Burak.ErrorCode(edit));
        Assert.Single((await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("saidBy").EnumerateArray());
        Assert.Single(await r.Burak.Summary(r.ProjectId));

        // A valid change of speakers replaces the set; a person who left stays listed as left.
        var changed = await r.Burak.Json(await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone.", "Siparisler telefonla gelir.", saidBy: [r.Id2]));
        Assert.Equal(r.Id2, Assert.Single(changed.GetProperty("saidBy").EnumerateArray()).GetProperty("id").GetGuid());
        f.WithDb(db => { db.ProjectMembers.Remove(db.ProjectMembers.Single(m => m.ProjectId == r.ProjectId && m.UserId == r.Id2)); db.SaveChanges(); return 0; });
        Assert.True((await r.Burak.StatementOf(r.ProjectId, statement)).GetProperty("saidBy")[0].GetProperty("left").GetBoolean());
    }

    [Fact]
    public async Task The_conversation_is_the_active_one_else_the_latest_else_none()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        int? Number(JsonElement s) =>
            s.GetProperty("conversationNumber").ValueKind == JsonValueKind.Null ? null : s.GetProperty("conversationNumber").GetInt32();

        // A project with no conversation at all (the API always makes one, so it is seeded).
        var bare = f.SeedProject();
        Assert.Null(Number(await r.Burak.AddStatement(bare)));

        var inFirst = await r.Burak.AddStatement(r.ProjectId); // conversation 1 is active
        Assert.Equal(1, Number(inFirst));
        f.Clock.Advance(TimeSpan.FromSeconds(1));

        await r.Burak.Post(FinishUrl(r.ProjectId));
        var afterFinish = await r.Burak.AddStatement(r.ProjectId); // none active: the latest
        Assert.Equal(1, Number(afterFinish));
        f.Clock.Advance(TimeSpan.FromSeconds(1));

        await r.Burak.StartConversation(r.ProjectId);
        var inSecond = await r.Burak.AddStatement(r.ProjectId);
        Assert.Equal(2, Number(inSecond));
        // The earlier ones keep their own conversation.
        Assert.Equal(new int?[] { 1, 1, 2 }, (await r.Owner1.Summary(r.ProjectId)).Select(Number));
        // A new wording records the conversation it was made in (the active one), version 1 the one it began in.
        await r.Burak.Edit(r.ProjectId, inFirst.Id(), "Changed.", "Degisti.");
        var second = f.WithDb(db => db.Conversations.Single(c => c.ProjectId == r.ProjectId && c.Number == 2).Id);
        var first = f.WithDb(db => db.Conversations.Single(c => c.ProjectId == r.ProjectId && c.Number == 1).Id);
        Assert.Equal(first, f.WithDb(db => db.SummaryStatementVersions.Single(v => v.StatementId == inFirst.Id() && v.Version == 1).ConversationId));
        Assert.Equal(second, f.WithDb(db => db.SummaryStatementVersions.Single(v => v.StatementId == inFirst.Id() && v.Version == 2).ConversationId));
        Assert.Equal(1, Number(await r.Burak.StatementOf(r.ProjectId, inFirst.Id()))); // the statement keeps where it began
    }

    [Fact]
    public async Task A_statement_needs_every_language_within_the_limit_and_a_valid_group_and_source()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        Task<HttpResponseMessage> Add(object? text = null, string group = "early", string source = "discussion") =>
            r.Burak.Post(ConsultantSummaryUrl(r.ProjectId), new { group, text = text ?? Texts(), source });

        Assert.Equal("text_required", await Code(r.Burak, Add(new { en = "Only English." })));
        Assert.Equal("text_required", await Code(r.Burak, Add(new { tr = "Sadece Turkce." })));
        Assert.Equal("text_required", await Code(r.Burak, Add(new { en = "Fine.", tr = "   " })));
        Assert.Equal("text_required", await Code(r.Burak, Add(new { en = "Fine.", tr = "a\u0007b" })));
        Assert.Equal("text_too_long", await Code(r.Burak, Add(new { en = new string('a', 1001), tr = "Fine." })));
        Assert.Equal("text_too_long", await Code(r.Burak, Add(new { en = "Fine.", tr = new string('a', 1001) })));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId), new { group = "early", source = "discussion" })));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(Add(group: "confirmed")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(Add(group: "nonsense")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(Add(group: "1")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(Add(source: "nonsense")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Burak.Post(ConsultantSummaryUrl(r.ProjectId))));
        Assert.Empty(await r.Burak.Summary(r.ProjectId));

        // The limit counts the trimmed text, and every source is accepted.
        Assert.Equal(HttpStatusCode.Created, await Status(Add(new { en = "  " + new string('a', 1000) + " ", tr = new string('b', 1000) })));
        foreach (var source in new[] { "inPerson", "onPaper", "discussion" })
            Assert.Equal(source, (await r.Burak.AddStatement(r.ProjectId, source: source)).GetProperty("source").GetString());
        Assert.Equal(4, (await r.Burak.Summary(r.ProjectId)).Count);

        // The same rules on edit.
        var statement = (await r.Burak.Summary(r.ProjectId)).First().Id();
        Assert.Equal("text_required", await Code(r.Burak, r.Burak.Edit(r.ProjectId, statement, "", "Bos degil.")));
        Assert.Equal("text_too_long", await Code(r.Burak, r.Burak.Edit(r.ProjectId, statement, new string('a', 1001), "Fine.")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Burak.Edit(r.ProjectId, statement, "Fine.", "Fine.", group: "nonsense")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Burak.Edit(r.ProjectId, statement, "Fine.", "Fine.", source: "nonsense")));
    }

    [Fact]
    public async Task A_reaction_needs_a_valid_kind_and_a_correction_only_comes_with_not_right()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.React(r.ProjectId, statement, "right", "But actually...")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.React(r.ProjectId, statement, "maybe")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.React(r.ProjectId, statement, "confirmed")));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.Post(ReactionUrl(r.ProjectId, statement), new { })));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.Post(ReactionUrl(r.ProjectId, statement))));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.React(r.ProjectId, statement, "notRight", new string('a', 1001))));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(r.Owner1.React(r.ProjectId, statement, "notRight", "a\u0007b")));
        Assert.Empty((await r.Owner1.StatementOf(r.ProjectId, statement)).Reactions());

        // A blank correction is no correction; a 1,000 character one is stored as written.
        Assert.Equal(JsonValueKind.Null,
            Assert.Single((await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", "   ")).Reactions()).GetProperty("correction").ValueKind);
        var long1000 = new string('a', 1000);
        Assert.Equal(long1000,
            Assert.Single((await r.Owner1.ReactOk(r.ProjectId, statement, "notRight", long1000)).Reactions())
                .GetProperty("correction").GetProperty("text").GetString());
    }
}
