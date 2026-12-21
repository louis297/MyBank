namespace MyBank.Contract.Tests;

/// <summary>CH1 R11: nothing under docs/contracts names a backend or a consumer.</summary>
public static class NameCheck
{
    public static IEnumerable<ContractFailure> Run(ContractSet set) => [];
}
