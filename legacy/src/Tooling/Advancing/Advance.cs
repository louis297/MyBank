namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R7 to R14: an advance, one operation of the tooling. It ends one business date in Fineract.
/// </summary>
public static class Advance
{
    /// <summary>Advances <paramref name="date"/> and gives back how many things it changed.</summary>
    public static Task<int> Run(FineractClient client, TimeProvider time, DateOnly date, TextWriter output) =>
        throw new NotImplementedException();
}
