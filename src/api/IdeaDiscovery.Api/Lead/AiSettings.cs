using System.Globalization;
using System.Text;

namespace IdeaDiscovery.Api.Lead;

public enum AiProvider { None, Anthropic, Fake }

// The AI provider's settings, read and checked once at startup (docs/engineering.md
// section 12). The provider and the model come from configuration, never from code.
public sealed record AiSettings(
    AiProvider Provider,
    string? Model,
    string? AnthropicApiKey,
    int TimeoutSeconds,
    int MaxDraftsPerProjectPerHour,
    int MaxDraftsPerDay,
    int MaxLeadCallsPerPersonPerHour = AiSettings.DefaultMaxLeadCallsPerPersonPerHour,
    int MaxTranslationsPerPersonPerDay = AiSettings.DefaultMaxTranslationsPerPersonPerDay,
    int MaxLeadCallsPerPersonPerDay = AiSettings.DefaultMaxLeadCallsPerPersonPerDay)
{
    // Half the project's hourly cap: one person can never use it all, yet an owner
    // answering the Lead every six minutes is not stopped.
    public const int DefaultMaxLeadCallsPerPersonPerHour = 10;
    // A quarter of the app's daily 200 translations: one person alone can never stop
    // translations for everyone, and no real owner writes 50 messages a day.
    public const int DefaultMaxTranslationsPerPersonPerDay = 50;
    // A quarter of the app's daily 200 drafts, and five hours at the hourly maximum: one
    // person alone can never stop the Lead for everyone, yet far above any real owner.
    public const int DefaultMaxLeadCallsPerPersonPerDay = 50;
    public const int DefaultTimeoutSeconds = 60;
    public const int DefaultMaxDraftsPerProjectPerHour = 20;
    public const int DefaultMaxDraftsPerDay = 200;

    // The API key is a secret, so it stays out of any text the record prints.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Provider = ").Append(Provider).Append(", Model = ").Append(Model);
        return true;
    }

    // Null when a problem was added to `problems`.
    public static AiSettings? Read(IConfiguration config, IHostEnvironment environment, StartupProblems problems)
    {
        var development = environment.IsDevelopment();
        var valid = true;

        var raw = config["Ai:Provider"];
        var provider = AiProvider.None;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            if (raw.Trim().Equals("Anthropic", StringComparison.OrdinalIgnoreCase)) provider = AiProvider.Anthropic;
            else if (raw.Trim().Equals("Fake", StringComparison.OrdinalIgnoreCase)) provider = AiProvider.Fake;
            else
            {
                // The value is not repeated: a setting in the wrong place can be a secret.
                problems.Add($"Ai:Provider is not a known provider. Use Anthropic{(development ? " or Fake" : "")}.");
                valid = false;
            }
        }
        else if (!development)
        {
            problems.Add("Ai:Provider is not set. Use Anthropic.");
            valid = false;
        }

        // The fake model answers from a script: it must never stand in for the real one.
        if (provider == AiProvider.Fake && !development)
        {
            problems.Add("Ai:Provider Fake is for Development only.");
            valid = false;
        }

        var model = config["Ai:Model"];
        var apiKey = config["Ai:Anthropic:ApiKey"];
        if (provider == AiProvider.Anthropic)
        {
            if (string.IsNullOrWhiteSpace(model))
            {
                problems.Add("Ai:Model is not set. It is required with Ai:Provider Anthropic.");
                valid = false;
            }
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                problems.Add("Ai:Anthropic:ApiKey is not set. It is required with Ai:Provider Anthropic.");
                valid = false;
            }
        }

        var timeout = ReadPositive(config, "Ai:TimeoutSeconds", DefaultTimeoutSeconds, problems, ref valid);
        var perHour = ReadPositive(config, "Ai:MaxDraftsPerProjectPerHour", DefaultMaxDraftsPerProjectPerHour, problems, ref valid);
        var perDay = ReadPositive(config, "Ai:MaxDraftsPerDay", DefaultMaxDraftsPerDay, problems, ref valid);
        var perPerson = ReadPositive(config, "Ai:MaxLeadCallsPerPersonPerHour", DefaultMaxLeadCallsPerPersonPerHour, problems, ref valid);
        var translationsPerPerson = ReadPositive(config, "Ai:MaxTranslationsPerPersonPerDay", DefaultMaxTranslationsPerPersonPerDay, problems, ref valid);
        var perPersonPerDay = ReadPositive(config, "Ai:MaxLeadCallsPerPersonPerDay", DefaultMaxLeadCallsPerPersonPerDay, problems, ref valid);

        if (!valid) return null;
        return new AiSettings(
            provider,
            string.IsNullOrWhiteSpace(model) ? null : model.Trim(),
            string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim(),
            timeout, perHour, perDay, perPerson, translationsPerPerson, perPersonPerDay);
    }

    private static int ReadPositive(IConfiguration config, string key, int fallback, StartupProblems problems, ref bool valid)
    {
        var raw = config[key];
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        if (int.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0) return value;
        problems.Add($"{key} must be a whole number above zero.");
        valid = false;
        return fallback;
    }
}
