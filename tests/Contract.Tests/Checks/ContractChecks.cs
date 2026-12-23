namespace MyBank.Contract.Tests;

/// <summary>
/// Every check of the contract's files (CH1 R1 to R12, CH10 R35 to R37), run on the folder docs/contracts under a root: the real
/// repository, or a copy that a test made. Gives back every failure found.
/// </summary>
public static class ContractChecks
{
    public static IReadOnlyList<ContractFailure> Run(string root)
    {
        var set = ContractSet.Load(root);
        return
        [
            .. FilesCheck.Run(set),
            .. set.Versions.SelectMany(DocumentCheck.Run),
            .. set.Versions.SelectMany(SchemaCheck.Run),
            .. set.Versions.SelectMany(ErrorKindCheck.Run),
            .. set.Versions.SelectMany(ExampleCheck.Run),
            .. NameCheck.Run(set),
            .. LandedCheck.Run(set),
            .. set.Versions.SelectMany(version => ChangeCheck.Run(version).Failures),
        ];
    }
}
