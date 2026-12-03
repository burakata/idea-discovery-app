namespace IdeaDiscovery.Api.Privacy;

public static class PrivacyEndpoints
{
    // Anonymous on purpose: the privacy notice is read before signing in. It returns
    // the two configured values and nothing else.
    public static void MapPrivacy(this IEndpointRouteBuilder app) =>
        app.MapGet("/privacy/contact", (PrivacySettings settings) =>
                Results.Ok(new { name = settings.ControllerName, email = settings.ContactEmail }))
            .AllowAnonymous();
}
