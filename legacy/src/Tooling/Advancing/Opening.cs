namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R1, R3 to R6: opening, one operation of the tooling. It makes Fineract ready for its first business date: it
/// switches off every job that is on, and sets the first business date on a Fineract that has none.
/// </summary>
public static class Opening
{
    /// <summary>Opens Fineract and gives back how many things it changed.</summary>
    public static Task<int> Run(FineractClient client, BankInput input, TextWriter output) =>
        throw new NotImplementedException();
}
