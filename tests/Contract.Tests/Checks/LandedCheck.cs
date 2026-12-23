namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R35: the landed description, <c>openapi.landed.yaml</c>, is there for a version that has landed and for no other, it has
/// that version, and it is written as CH1 R5 to R9 say.
/// </summary>
public static class LandedCheck
{
    private const string None = "none";

    public static IEnumerable<ContractFailure> Run(ContractSet set) => set.Versions.SelectMany(version => Run(set, version));

    private static IEnumerable<ContractFailure> Run(ContractSet set, VersionFolder version)
    {
        // Without one table, or without a row in it, the check of the files says so.
        if (set.Readme is not { } readme || VersionTable.Landed(readme, version.Major) is not { } landed)
        {
            return [];
        }

        var path = ContractPaths.Landed(version.Major);
        if (version.Landed is not { } description)
        {
            return landed == None ? [] : [new ContractFailure(path, string.Empty, $"the file is missing, and Landed is {landed}")];
        }

        if (landed == None)
        {
            return [new ContractFailure(path, string.Empty, $"the description of a version that has landed, and Landed is {None}")];
        }

        IEnumerable<ContractFailure> other = description.Version is { } written && written != landed
            ? [new ContractFailure(path, "info.version", $"the version is {written}, and Landed is {landed}")]
            : [];
        return other
            .Concat(DocumentCheck.Run(description, version.Major))
            .Concat(SchemaCheck.Run(description))
            .Concat(ErrorKindCheck.Run(description));
    }
}
