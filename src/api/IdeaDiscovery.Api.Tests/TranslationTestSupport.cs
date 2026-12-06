using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Translations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the translation tests. The worker runs in the background in real time;
// tests wait for what they expect, and wait a short while to see that nothing more happens.
public static class TranslationTestSupport
{
    public sealed record Page(JsonElement Messages, JsonElement Updated, string Cursor, string Raw);

    public static FakeTranslationModel TranslationFake(this WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<FakeTranslationModel>();

    public static void WakeTranslations(this WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<TranslationQueue>().Wake();

    public static List<MessageTranslation> Translations(this WebApplicationFactory<Program> host) =>
        host.Db(db => db.MessageTranslations.AsNoTracking().OrderBy(t => t.CreatedAt).ThenBy(t => t.Language).ToList());

    public static void SetLanguage(this WebApplicationFactory<Program> host, Guid userId, string language) =>
        host.Db(db => db.Users.Where(u => u.Id == userId).ExecuteUpdate(s => s.SetProperty(u => u.UiLanguage, language)));

    // Waits until every message has a settled row for every other language (the fake never fails by itself).
    public static Task Drained(this WebApplicationFactory<Program> host) =>
        WaitUntil(() => host.Db(db =>
            db.MessageTranslations.Count() >= db.Messages.Count() * (Languages.All.Count - 1)), "all translations");

    public static async Task<Page> ReadPage(this Person person, Guid projectId, int number, string? after = null)
    {
        var response = await person.Http.GetAsync(MessagesUrl(projectId, number, after));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        var json = await person.Json(response);
        return new Page(json.GetProperty("messages"), json.GetProperty("updated"), json.GetProperty("cursor").GetString()!, raw);
    }

    // The translation of a message as the page shows it: null when it is JSON null.
    public static string? TranslationOf(JsonElement messages, Guid id)
    {
        var message = messages.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == id);
        var translation = message.GetProperty("translation");
        return translation.ValueKind == JsonValueKind.Null ? null : translation.GetString();
    }

    public static string LanguageOf(JsonElement messages, Guid id) =>
        messages.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == id).GetProperty("language").GetString()!;
}
