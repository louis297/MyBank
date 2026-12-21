namespace MyBank.Contract.Tests;

/// <summary>
/// One thing wrong with the contract's files (CH1 R12): the file, by its path from the root; the place in it, which
/// may be empty when the failure is about the file as a whole; and what is wrong.
/// </summary>
public sealed record ContractFailure(string File, string Place, string What)
{
    public override string ToString() => Place.Length == 0 ? $"{File}: {What}" : $"{File}: {Place}: {What}";
}
