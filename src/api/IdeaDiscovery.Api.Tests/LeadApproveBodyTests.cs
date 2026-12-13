using System.Net;
using System.Net.Http.Headers;
using System.Text;
using IdeaDiscovery.Api.Data;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Approving with a body that cannot be read must refuse, never publish the unedited draft.
public class LeadApproveBodyTests
{
    // A body of unknown length is sent chunked, with no Content-Length.
    private sealed class ChunkedContent(string text) : HttpContent
    {
        private readonly byte[] _bytes = Encoding.UTF8.GetBytes(text);
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) =>
            stream.WriteAsync(_bytes, 0, _bytes.Length);
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    private static async Task<HttpResponseMessage> PostRaw(Person burak, string url, HttpContent? content, string? contentType)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        if (content is not null && contentType is not null) content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        request.Headers.TryAddWithoutValidation("Origin", RoomsFactory.BaseUrl);
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", await burak.CsrfToken());
        return await burak.Http.SendAsync(request);
    }

    private static async Task<(Room Room, Draft Draft)> ReadyDraft(RoomsFactory f)
    {
        var r = await NewRoom(f, f);
        f.Tick();
        await r.Owner1.PostMessage(r.ProjectId, "We run two depots.");
        return (r, await r.Burak.WaitForState(r.ProjectId, "ready"));
    }

    private static void AssertNothingPublished(Room r, RoomsFactory f)
    {
        Assert.Equal(LeadDraftState.Ready, f.WithDb(db => db.LeadDrafts.Single().State));
        Assert.Equal(0, f.WithDb(db => db.Messages.Count(m => m.AuthorKind == MessageAuthorKind.Assistant)));
    }

    [Theory]
    [InlineData("text/plain", "A different wording.")]
    [InlineData("application/json", "{\"txt\":{\"en\":\"Edited\"}}")]
    [InlineData("application/json", "{\"text\":{\"EN\":\"Edited\"}}")]
    [InlineData("application/json", "{\"text\":{\"en\":\"Edited\",\"xx\":\"Another edit\"}}")]
    public async Task An_unreadable_or_unknown_edit_cannot_approve_the_original_summary_proposal(string type, string content)
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var run = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var id = Assert.Single(run.Proposals).GetProperty("id").GetGuid();
        var url = ProposalUrl(r.ProjectId, id, "approve");

        var refused = await PostRaw(r.Burak, url, new ChunkedContent(content), type);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(id, Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await PostRaw(r.Burak, url, null, null)).StatusCode);
    }

    [Fact]
    public async Task A_chunked_malformed_json_body_is_refused_and_nothing_is_posted()
    {
        using var f = new RoomsFactory();
        var (r, draft) = await ReadyDraft(f);
        var response = await PostRaw(r.Burak, ApproveUrl(r.ProjectId, draft.Id), new ChunkedContent("{\"text\": "), "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await r.Burak.ErrorCode(response));
        AssertNothingPublished(r, f);
    }

    [Fact]
    public async Task A_malformed_body_with_another_content_type_is_refused_and_nothing_is_posted()
    {
        using var f = new RoomsFactory();
        var (r, draft) = await ReadyDraft(f);
        var response = await PostRaw(r.Burak, ApproveUrl(r.ProjectId, draft.Id),
            new StringContent("{\"text\": \"x\"}", Encoding.UTF8), "text/plain");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await r.Burak.ErrorCode(response));
        AssertNothingPublished(r, f);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"txt\":\"edited\"}")]
    public async Task A_json_body_that_is_not_an_object_with_only_text_is_refused_and_nothing_is_posted(string body)
    {
        using var f = new RoomsFactory();
        var (r, draft) = await ReadyDraft(f);
        var response = await PostRaw(r.Burak, ApproveUrl(r.ProjectId, draft.Id), new StringContent(body, Encoding.UTF8), "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_request", await r.Burak.ErrorCode(response));
        AssertNothingPublished(r, f);
    }

    [Fact]
    public async Task Approving_with_no_body_still_posts_the_draft_unedited()
    {
        using var f = new RoomsFactory();
        var (r, draft) = await ReadyDraft(f);
        var response = await PostRaw(r.Burak, ApproveUrl(r.ProjectId, draft.Id), null, null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(LeadDraftState.Approved, f.WithDb(db => db.LeadDrafts.Single().State));
    }
}
