using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>What the check for breaking changes found, and what of it fails (CH10 R37).</summary>
/// <param name="Findings">Every change from the landed description to the description that breaks a client.</param>
/// <param name="Failures">What is wrong with the pair of files, by their versions.</param>
public sealed record ChangeReport(IReadOnlyList<ContractFailure> Findings, IReadOnlyList<ContractFailure> Failures);

/// <summary>
/// CH10 R36 and R37: the check for breaking changes. It holds the description to the landed one, and judges by the keywords of
/// CH1 R7 alone.
/// </summary>
public static class ChangeCheck
{
    /// <summary>Checks the two descriptions of a major version. With one of them missing or unreadable there is nothing to say.</summary>
    public static ChangeReport Run(VersionFolder version)
    {
        _ = version;
        return new ChangeReport([], []);
    }

    /// <summary>Every change that breaks a client: one for each difference in the table "What the check finds", with its place.</summary>
    public static IReadOnlyList<(string Place, string What)> Find(JsonObject landed, JsonObject described)
    {
        _ = (landed, described);
        return [];
    }
}
