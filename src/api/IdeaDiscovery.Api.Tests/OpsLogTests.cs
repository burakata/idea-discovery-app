using System.Collections.Concurrent;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Mail;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The operational log (docs/deployment.md, "Reading the logs"): a failed AI call and a failed email
// each leave one line with the event name, and no line holds what people wrote, an address or a link.
public class OpsLogTests
{
    // Every entry at any level, with its exception, so a logged exception cannot hide a leak.
    private sealed class AllLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}")) : "";
            Lines.Enqueue($"{formatter(state, exception)} {properties} {exception}");
        }
        public void Dispose() { }
    }

    private sealed class FailingSender : IEmailSender
    {
        public Task SendAsync(string to, string subject, EmailBody body, CancellationToken cancellationToken) =>
            // Deliberately holds the address and body, and so the link: logging the message would leak them.
            throw new EmailDeliveryException($"refused {to} {body.Text} {body.Html}", 3, 503);
    }

    [Fact]
    public async Task A_failed_ai_call_logs_one_ai_call_line_without_the_message_or_provider_text()
    {
        using var f = new RoomsFactory();
        var log = new AllLog();
        using var host = f.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(log)));
        var r = await NewRoom(host, f);
        host.Services.GetRequiredService<FakeLeadModel>().Respond((_, _) => Task.FromException<string>(new LeadModelException("rate_limited", 429)));

        f.Tick();
        await r.Owner1.PostMessage(r.ProjectId, "We move pallets by hand.");
        var failed = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("failed", failed.State);

        var line = Assert.Single(log.Lines, l => l.StartsWith("ai_call lead_draft failed"));
        Assert.Contains("error=rate_limited", line);
        Assert.Contains("status=429", line);
        Assert.Contains($"project={r.ProjectId}", line);
        Assert.DoesNotContain("pallets", string.Join("\n", log.Lines));
        Assert.DoesNotContain("example.com", string.Join("\n", log.Lines));
    }

    [Fact]
    public async Task A_failed_email_logs_email_send_failed_without_the_address_or_link()
    {
        using var f = new RoomsFactory();
        var log = new AllLog();
        using var host = f.WithWebHostBuilder(b =>
        {
            b.ConfigureServices(s => s.AddSingleton<IEmailSender>(new FailingSender()));
            b.ConfigureLogging(l => l.AddProvider(log));
        });
        var person = new Person(host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(RoomsFactory.BaseUrl), AllowAutoRedirect = false, HandleCookies = true,
        }));

        var response = await person.Post("/auth/request-link", new { email = RoomsFactory.ConsultantEmail });
        Assert.Equal(System.Net.HttpStatusCode.Accepted, response.StatusCode);
        await WaitUntil(() => log.Lines.Any(l => l.StartsWith("email_send sign_in failed")), "the email failure line");

        var line = log.Lines.First(l => l.StartsWith("email_send sign_in failed"));
        Assert.Contains("attempt=3", line);
        Assert.Contains("status=503", line);
        var all = string.Join("\n", log.Lines);
        Assert.DoesNotContain("consultant@rooms.test", all);
        Assert.DoesNotContain("sign-in#", all);
        Assert.DoesNotContain("rooms.test/", all);
    }
}
