namespace IdeaDiscovery.Api.Privacy;

// Who the privacy notice names as responsible, and how to reach them. Both come from
// settings and never from the repository, which is public. Required outside
// Development, where appsettings.Development.json holds placeholders
// (docs/engineering.md section 12).
public sealed record PrivacySettings(string ControllerName, string ContactEmail)
{
    // Null when a problem was added to `problems`.
    public static PrivacySettings? Read(IConfiguration config, IHostEnvironment environment, StartupProblems problems)
    {
        var name = config["Privacy:ControllerName"]?.Trim();
        var email = config["Privacy:ContactEmail"]?.Trim();
        var valid = true;

        if (string.IsNullOrEmpty(name) && !environment.IsDevelopment())
        {
            problems.Add("Privacy:ControllerName is not set. Set it to the name of the person responsible for the data, as the privacy notice shows it.");
            valid = false;
        }
        if (string.IsNullOrEmpty(email) && !environment.IsDevelopment())
        {
            problems.Add("Privacy:ContactEmail is not set. Set it to the address people can write to about their data.");
            valid = false;
        }

        return valid ? new PrivacySettings(name ?? "", email ?? "") : null;
    }
}
