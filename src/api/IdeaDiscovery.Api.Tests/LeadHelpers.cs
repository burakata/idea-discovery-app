using System.Diagnostics;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the Lead's ordinary tests (LeadTests.cs). The protected LeadTestSupport
// stays as it was written; these are for what the tests-first run did not need.
// A "host" is a started app: a RoomsFactory itself, or one made from it with
// WithWebHostBuilder to change a setting. Hosts made from one RoomsFactory share its
// database and its clock, and a host that nobody touches is never started.
public static class LeadHelpers
{
    public sealed record Room(
        WebApplicationFactory<Program> Host, RoomsFactory F, Person Burak, Guid ProjectId, int Number,
        Guid Owner1Id, Person Owner1, Guid Owner2Id, Person Owner2);

    public static T Db<T>(this WebApplicationFactory<Program> host, Func<AppDbContext, T> work)
    {
        using var scope = host.Services.CreateScope();
        return work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public static Person Browser(this WebApplicationFactory<Program> host) =>
        new(host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(RoomsFactory.BaseUrl),
            AllowAutoRedirect = false,
            HandleCookies = true,
        }));

    public static async Task<Person> SignIn(this WebApplicationFactory<Program> host, Guid userId)
    {
        string link;
        using (var scope = host.Services.CreateScope())
            link = await scope.ServiceProvider.GetRequiredService<SignInLinks>().ForUserAsync(userId);
        var person = host.Browser();
        var response = await person.Redeem(RoomsFactory.TokenOf(link));
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return person;
    }

    public static Guid ConsultantId(this WebApplicationFactory<Program> host) =>
        host.Db(db => db.Users.Single(u => u.Email == RoomsFactory.ConsultantEmail).Id);

    public static Guid SeedOwnerIn(this WebApplicationFactory<Program> host, RoomsFactory f, string email, string name, string? language = null) =>
        host.Db(db =>
        {
            var user = new User
            {
                Id = Guid.NewGuid(), Email = Emails.Normalise(email), DisplayName = name, CreatedAt = f.Now,
                UiLanguage = language ?? Languages.Default,
            };
            db.Users.Add(user);
            db.SaveChanges();
            return user.Id;
        });

    public static void AddMember(this WebApplicationFactory<Program> host, RoomsFactory f, Guid projectId, Guid userId) =>
        host.Db(db =>
        {
            db.ProjectMembers.Add(new ProjectMember
            {
                Id = Guid.NewGuid(), ProjectId = projectId, UserId = userId, Role = MemberRole.Owner, JoinedAt = f.Now,
            });
            db.SaveChanges();
            return 0;
        });

    // Burak, a project with its first conversation, and two owners signed in.
    public static async Task<Room> NewRoom(
        WebApplicationFactory<Program> host, RoomsFactory f, string title = "Warehouse idea",
        string ownerPrefix = "owner", string? ownerLanguage = null)
    {
        var burak = await host.SignIn(host.ConsultantId());
        var projectId = await burak.CreateProject(title);
        var o1 = host.SeedOwnerIn(f, $"{ownerPrefix}1@example.com", $"{ownerPrefix} Ayse", ownerLanguage);
        var o2 = host.SeedOwnerIn(f, $"{ownerPrefix}2@example.com", $"{ownerPrefix} Mehmet", ownerLanguage);
        host.AddMember(f, projectId, o1);
        host.AddMember(f, projectId, o2);
        var d1 = await host.SignIn(o1);
        var d2 = await host.SignIn(o2);
        var number = await burak.ActiveNumber(projectId);
        return new Room(host, f, burak, projectId, number, o1, d1, o2, d2);
    }

    // Messages and drafts get distinct creation times, so order never depends on ties.
    public static void Tick(this RoomsFactory f) => f.Clock.Advance(TimeSpan.FromSeconds(1));

    // Polls Burak's drafts route until the newest draft is in `state` (real time, about 10 seconds).
    public static async Task<Draft> WaitForState(this Person burak, Guid projectId, string state)
    {
        var limit = Stopwatch.StartNew();
        var seen = "no draft yet";
        while (limit.Elapsed < TimeSpan.FromSeconds(10))
        {
            var newest = (await burak.Drafts(projectId)).FirstOrDefault();
            if (newest?.State == state) return newest;
            if (newest is not null) seen = $"newest draft is '{newest.State}'";
            await Task.Delay(25);
        }
        throw new Xunit.Sdk.XunitException($"No draft reached '{state}' within 10 seconds ({seen}).");
    }

    public static async Task WaitUntil(Func<bool> condition, string what)
    {
        var limit = Stopwatch.StartNew();
        while (!condition())
        {
            if (limit.Elapsed > TimeSpan.FromSeconds(10)) throw new Xunit.Sdk.XunitException($"Timed out waiting for {what}.");
            await Task.Delay(25);
        }
    }
}
