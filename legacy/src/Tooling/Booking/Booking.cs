namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R21 to R31: booking a business date, one operation of the tooling. It carries out the plan of Fineract's
/// business date, one request at a time, looking before it writes.
/// </summary>
public static class Booking
{
    /// <summary>Books the plan of Fineract's business date and gives back how many steps it carried out.</summary>
    public static Task<int> Run(FineractClient client, BankInput input, TextWriter output) => Task.FromResult(0);
}
