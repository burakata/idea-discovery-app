namespace IdeaDiscovery.Api.Deletion;

// The deletion statements, loaded from the build output (copied from deploy/). They are the
// ones deploy/cleanup.sh runs, so they are never written in code.
public sealed record DeletionScripts(string Person, string Project)
{
    // Throws, saying what is wrong, when a file is missing or empty: the app refuses to start.
    public static DeletionScripts LoadFromBuildOutput() => new(Load("delete-person.sql"), Load("delete-project.sql"));

    private static string Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Sql", name);
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException($"The deletion statements are missing or empty. Add {path} (it is built from deploy/{name}).");
        return text;
    }
}
