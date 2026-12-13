using System.Globalization;
using System.Security.Cryptography;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Auth;

// Issues one-time links. The raw token exists only in the returned link.
public sealed class SignInLinks(AppDbContext db, TokenHasher hasher, AuthSettings settings, TimeProvider clock)
{
    public static readonly TimeSpan SignInLifetime = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public const int MaxCodeFailures = 5;
    public const int MaxDailyCodeFailures = 10;

    // The people whose codes are off: too many wrong guesses in the last day. A query, so
    // the redeem can check it inside its own update. Revoked and expired rows count too,
    // so asking again does not start afresh.
    internal static IQueryable<Guid?> OverDailyCodeLimit(AppDbContext db, DateTime now)
    {
        var day = now - TimeSpan.FromHours(24);
        return db.SignInTokens
            .Where(t => t.UserId != null && t.CreatedAt > day)
            .GroupBy(t => t.UserId)
            .Where(g => g.Sum(t => t.FailedCodeAttempts) >= MaxDailyCodeFailures)
            .Select(g => g.Key);
    }

    // Only the email requested by the person themselves offers a code, and none
    // once that person is over the daily limit.
    public async Task<(string Link, string? Code)> ForRequestAsync(Guid userId)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var row = new SignInToken { Purpose = TokenPurpose.SignIn, UserId = userId };

        if (await OverDailyCodeLimit(db, now).ContainsAsync(userId))
            return (await IssueAsync(row, SignInLifetime), null);

        var since = now - CodeLifetime;
        var previous = await db.SignInTokens
            .Where(t => t.UserId == userId && t.CreatedAt > since && t.CodeHash != null)
            .Select(t => new { t.Id, t.CodeHash }).ToListAsync();
        string code;
        do
        {
            code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        } while (previous.Any(t => hasher.MatchesCode(t.Id, code, t.CodeHash!)));

        return (await IssueAsync(row, SignInLifetime, code), code);
    }

    // The caller has checked that the user exists.
    public Task<string> ForUserAsync(Guid userId) =>
        IssueAsync(new SignInToken { Purpose = TokenPurpose.SignIn, UserId = userId }, SignInLifetime);

    // Whether the invitation is still open is checked when the link is used,
    // and by the consultant endpoint that hands the link out.
    public Task<string> ForInvitationAsync(Guid invitationId) =>
        IssueAsync(new SignInToken { Purpose = TokenPurpose.Invitation, InvitationId = invitationId }, InvitationLifetime);

    private async Task<string> IssueAsync(SignInToken row, TimeSpan lifetime, string? code = null)
    {
        var token = TokenHasher.NewToken();
        var now = clock.GetUtcNow().UtcDateTime;
        row.Id = Guid.NewGuid();
        row.TokenHash = hasher.Hash(token);
        if (code is not null) row.CodeHash = hasher.HashCodeFor(row.Id, code);
        row.CreatedAt = now;
        row.ExpiresAt = now + lifetime;
        db.SignInTokens.Add(row);
        await db.SaveChangesAsync();
        return $"{settings.LinkBase}/sign-in#t={token}";
    }
}
