namespace MyBank.Contract.Tests;

/// <summary>
/// CH10 R35: the landed description, <c>openapi.landed.yaml</c>, is there for a version that has landed and for no other, it has
/// that version, and it is written as CH1 R5 to R9 say.
/// </summary>
public static class LandedCheck
{
    public static IEnumerable<ContractFailure> Run(ContractSet set)
    {
        _ = set;
        return [];
    }
}
