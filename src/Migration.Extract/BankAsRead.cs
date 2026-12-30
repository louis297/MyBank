namespace MyBank.Migration.Extract;

/// <summary>
/// What one run read of the legacy bank: the date it is as at, and the records of each data file (MG4, "Domain types").
/// It is made only of a Fineract for which nothing was found that refuses an extract.
/// </summary>
internal sealed record BankAsRead(DateOnly AsAt, IReadOnlyDictionary<string, IReadOnlyList<string>> Records);

/// <summary>What the reading of the legacy bank came to: the bank, or everything the extract is refused for.</summary>
internal abstract record WhatWasFound
{
    private WhatWasFound()
    {
    }

    public sealed record Bank(BankAsRead Read) : WhatWasFound;

    public sealed record Refused(IReadOnlyList<string> Lines) : WhatWasFound;
}
