using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the shared summary tests. They use only the public contract.
public static class SummaryTestSupport
{
    public static string SummaryUrl(Guid projectId) => $"/projects/{projectId}/summary";

    public static string ConsultantSummaryUrl(Guid projectId, Guid? statementId = null, string? action = null) =>
        $"/consultant/projects/{projectId}/summary" +
        (statementId is null ? "" : $"/{statementId}") + (action is null ? "" : $"/{action}");

    public static string ReactionUrl(Guid projectId, Guid statementId, bool remove = false) =>
        $"/projects/{projectId}/summary/{statementId}/reaction" + (remove ? "/remove" : "");

    public static object Texts(string en = "Orders arrive by phone.", string tr = "Siparisler telefonla gelir.") =>
        new { en, tr };

    // Burak adds a statement and expects 201; returns it as the API shows it.
    public static async Task<JsonElement> AddStatement(
        this Person burak, Guid projectId, string group = "early", string en = "Orders arrive by phone.",
        string tr = "Siparisler telefonla gelir.", string source = "discussion", Guid[]? saidBy = null)
    {
        var response = await burak.Post(ConsultantSummaryUrl(projectId),
            new { group, text = Texts(en, tr), source, saidBy });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await burak.Json(response);
    }

    public static async Task<List<JsonElement>> Summary(this Person person, Guid projectId)
    {
        var response = await person.Http.GetAsync(SummaryUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await person.Json(response)).GetProperty("statements").EnumerateArray().ToList();
    }

    public static async Task<JsonElement> StatementOf(this Person person, Guid projectId, Guid statementId) =>
        (await person.Summary(projectId)).Single(s => s.GetProperty("id").GetGuid() == statementId);

    public static Task<HttpResponseMessage> React(
        this Person owner, Guid projectId, Guid statementId, string kind, string? correction = null, int version = 1) =>
        owner.Post(ReactionUrl(projectId, statementId), new { version, kind, correction });

    public static async Task<JsonElement> ReactOk(
        this Person owner, Guid projectId, Guid statementId, string kind, string? correction = null, int version = 1)
    {
        var response = await owner.React(projectId, statementId, kind, correction, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await owner.Json(response);
    }

    public static Task<HttpResponseMessage> Edit(
        this Person burak, Guid projectId, Guid statementId, string en, string tr, string? group = null,
        string? source = null, Guid[]? saidBy = null) =>
        burak.Post(ConsultantSummaryUrl(projectId, statementId, "edit"),
            new { text = Texts(en, tr), group, source, saidBy });

    public static Guid Id(this JsonElement statement) => statement.GetProperty("id").GetGuid();

    public static string Group(this JsonElement statement) => statement.GetProperty("group").GetString()!;

    public static string TextEn(this JsonElement statement) => statement.GetProperty("text").GetProperty("en").GetString()!;

    public static List<JsonElement> Reactions(this JsonElement statement) =>
        statement.GetProperty("reactions").EnumerateArray().ToList();

    public static async Task StartConversation(this Person burak, Guid projectId) =>
        Assert.Equal(HttpStatusCode.Created, (await burak.Post(StartUrl(projectId))).StatusCode);

    // The audit rows for a project, oldest first: action and details.
    public static List<(string Action, string? Details)> Audit(this RoomsFactory f, Guid projectId, string prefix = "summary_") =>
        f.WithDb(db => db.AuditEvents.Where(a => a.ProjectId == projectId && a.Action.StartsWith(prefix))
            .OrderBy(a => a.CreatedAt).AsEnumerable().Select(a => (a.Action, a.Details)).ToList());
}
