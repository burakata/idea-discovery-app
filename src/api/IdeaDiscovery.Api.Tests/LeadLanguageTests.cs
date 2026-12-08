using IdeaDiscovery.Api.Data;
using Microsoft.Extensions.DependencyInjection;
using IdeaDiscovery.Api.Lead;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

public class LeadLanguageTests
{
    // The draft was made while the owner's message was labelled English; the translation worker
    // then corrected the label to Turkish (SAME_LANGUAGE). The worker, picking the draft up after a
    // restart, must answer in the corrected language, and the draft must say so.
    [Fact]
    public async Task The_worker_uses_the_language_the_message_has_when_it_runs_and_stores_it_on_the_draft()
    {
        using var f = new RoomsFactory();
        var draftId = Guid.NewGuid();
        Guid projectId;
        using (var first = f.WithWebHostBuilder(_ => { }))
        {
            var r = await NewRoom(first, f);
            projectId = r.ProjectId;
            first.Db(db =>
            {
                var conversationId = db.Conversations.Single(c => c.ProjectId == r.ProjectId).Id;
                var message = new IdeaDiscovery.Api.Data.Message
                {
                    Id = Guid.NewGuid(), ConversationId = conversationId, AuthorKind = MessageAuthorKind.Person,
                    AuthorId = r.Owner1Id, Sequence = 1, Text = "Stoku daha hizli tasimak istiyoruz.",
                    Language = "en", CreatedAt = f.Now,
                };
                db.Messages.Add(message);
                db.LeadDrafts.Add(new LeadDraft
                {
                    Id = draftId, ProjectId = r.ProjectId, ConversationId = conversationId,
                    State = LeadDraftState.Drafting, Trigger = LeadDraftTrigger.OwnerMessage, AnswersMessageId = message.Id,
                    Language = "en", PromptVersion = "old", Attempts = 1, CreatedAt = f.Now, UpdatedAt = f.Now,
                });
                db.SaveChanges();
                // The translation worker's correction, before the Lead's worker runs.
                message.Language = "tr";
                db.SaveChanges();
                return 0;
            });
        }

        using var second = f.WithWebHostBuilder(_ => { });
        var burak = await second.SignIn(second.ConsultantId());
        var draft = await burak.WaitForDraft(projectId);

        Assert.Equal(draftId, draft.Id);
        Assert.Equal("tr", draft.Language);
        Assert.Equal("tr", second.Services.GetRequiredService<FakeLeadModel>().Calls.Single().Language);
        Assert.Equal("tr", second.Db(db => db.LeadDrafts.Single(d => d.Id == draftId).Language));
    }
}
