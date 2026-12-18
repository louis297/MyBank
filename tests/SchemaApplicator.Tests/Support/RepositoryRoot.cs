namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>Finds the real repository: the first folder above the test assembly that holds MyBank.slnx.</summary>
public static class RepositoryRoot
{
    public static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "MyBank.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"No folder above {AppContext.BaseDirectory} holds MyBank.slnx.");
    }

    /// <summary>The folder of the real schema scripts.</summary>
    public static string SchemaFolder => Path.Combine(Find(), "database", "schema");
}
