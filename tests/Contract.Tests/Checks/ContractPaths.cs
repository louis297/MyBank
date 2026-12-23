namespace MyBank.Contract.Tests;

/// <summary>Where the contract's files are, as paths from the root of the repository (CH1 R1).</summary>
public static class ContractPaths
{
    public const string Folder = "docs/contracts";
    public const string Readme = "docs/contracts/README.md";
    public const string DescriptionName = "openapi.yaml";
    public const string LandedName = "openapi.landed.yaml";
    public const string ChangelogName = "CHANGELOG.md";
    public const string ExamplesName = "examples";

    /// <summary>The folder of a major version: docs/contracts/v1.</summary>
    public static string VersionFolder(int major) => $"{Folder}/v{major}";

    public static string Description(int major) => $"{VersionFolder(major)}/{DescriptionName}";

    /// <summary>The landed description: that of the version that the bank serves (CH10 R35).</summary>
    public static string Landed(int major) => $"{VersionFolder(major)}/{LandedName}";

    public static string Changelog(int major) => $"{VersionFolder(major)}/{ChangelogName}";

    public static string Examples(int major) => $"{VersionFolder(major)}/{ExamplesName}";
}
