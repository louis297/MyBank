namespace MyBank.Contract.Tests;

/// <summary>The prose of the contract description: what no schema can express.</summary>
internal static class Introduction
{
    /// <summary>The section of the description's introduction with this heading, to the next one.</summary>
    public static string Section(string heading)
    {
        var introduction = (string)Description.Read(RepositoryRoot.Find(), ContractPaths.Description(1)).Json!["info"]!["description"]!;
        var from = introduction.IndexOf($"## {heading}\n", StringComparison.Ordinal);
        Assert.That(from, Is.GreaterThanOrEqualTo(0), $"the introduction has a section \"{heading}\"");
        var next = introduction.IndexOf("\n## ", from + 1, StringComparison.Ordinal);
        return next < 0 ? introduction[from..] : introduction[from..next];
    }
}
