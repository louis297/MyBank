namespace MyBank.Architecture.Tests;

/// <summary>Finds the real repository: the first folder above the test assembly that holds MyBank.slnx.</summary>
public static class RepositoryRoot
{
    public const string SolutionFileName = "MyBank.slnx";

    public static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, SolutionFileName)))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException(
            $"No folder above {AppContext.BaseDirectory} holds {SolutionFileName}.");
    }
}
