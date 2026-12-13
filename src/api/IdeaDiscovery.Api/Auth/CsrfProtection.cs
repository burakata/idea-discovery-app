using Microsoft.AspNetCore.Antiforgery;

namespace IdeaDiscovery.Api.Auth;

// Every request that can change something, signed-out ones included, must come
// from the app's own origin and carry the antiforgery token.
public sealed class CsrfProtection(RequestDelegate next, AuthSettings settings, IAntiforgery antiforgery)
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!IsSafe(request.Method))
        {
            var origin = request.Headers.Origin.ToString();
            var originAllowed = settings.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
            if (!originAllowed || !await antiforgery.IsRequestValidAsync(context))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = "request_refused" });
                return;
            }
        }

        // Another tab may have changed the cookie since this page was loaded.
        // The header can only veto a request, never establish an identity.
        // The browser must still be able to discover the current session and CSRF token.
        var resync = HttpMethods.IsGet(request.Method) && (request.Path == "/auth/me" || request.Path == "/auth/csrf");
        if (!resync && request.Headers.TryGetValue("X-Expected-User", out var expected)
            && !string.Equals(expected.ToString(), SessionValidation.UserId(context.User)?.ToString() ?? "guest",
                StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new { error = "session_changed" });
            return;
        }
        await next(context);
    }

    private static bool IsSafe(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
        || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);
}
