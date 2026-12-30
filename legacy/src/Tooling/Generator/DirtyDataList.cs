namespace MyBank.Legacy.Tooling;

/// <summary>MG6 R30: the kinds of dirty data, in the order of the list.</summary>
public enum DirtyKind
{
    RateChanged,
    LongUnused,
    ClosedWithInterest,
    ClosedWithBalance,
    Blocked,
    NeverActivated,
    Undone,
    BackDated,
    SamePerson,
    NoTaxNumber,
    TaxNumberFails,
    TaxNumberSpelled,
    TaxNumberText,
}

/// <summary>MG6 R30: one record of one kind: its customer number or its account number, and what the line names besides.</summary>
public sealed record DirtyRecord(DirtyKind Kind, string Number, string? Beside = null)
{
    public string Line => string.Empty;
}

/// <summary>MG6 R30: what was made of dirty data in a bank, as at the close of a business date.</summary>
public sealed record DirtyDataList(IReadOnlyList<DirtyRecord> Records)
{
    public string Text => string.Empty;

    public static DirtyDataList Of(BankInput input, DateOnly date) => new([]);
}
