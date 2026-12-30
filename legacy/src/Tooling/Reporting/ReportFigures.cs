namespace MyBank.Legacy.Tooling;

/// <summary>LG5 R8: a customer as the list gives it: its legal form (<c>none</c> when it has none), its state, its external id.</summary>
public sealed record ReportedCustomer(string LegalForm, string State, string? ExternalId)
{
    /// <summary>MG6 R34: whether the customer has an identifier of the type of a tax number, whatever its text.</summary>
    public bool HasTaxNumber { get; init; }
}

/// <summary>The direction of a transaction, Fineract's <c>entryType</c>.</summary>
public enum EntryType
{
    Credit,
    Debit,
}

/// <summary>LG5 R10: a transaction of an account: its business date (<c>date</c>), its kind, its amount, its direction and whether it is reversed.</summary>
public sealed record ReportedTransaction(DateOnly Date, string Kind, decimal Amount, EntryType Entry, bool Reversed)
{
    /// <summary>The kinds of a hold and of a release, which move no money (R10).</summary>
    public const string Hold = "onHold";

    public const string Release = "release";

    /// <summary>R10: a transaction moves money when it is not reversed and is neither a hold nor a release.</summary>
    public bool MovesMoney => !Reversed && Kind is not (Hold or Release);
}

/// <summary>
/// LG5 R9, R12, R13: an account as the list gives it, with its transactions. <see cref="InterestAsAt"/> is
/// <c>summary.lastInterestCalculationDate</c>, or null when it has none.
/// </summary>
public sealed record ReportedAccount(
    string? ExternalId,
    string Product,
    string Currency,
    string State,
    decimal Balance,
    decimal OnHold,
    decimal InterestNotPosted,
    DateOnly? InterestAsAt,
    IReadOnlyList<ReportedTransaction> Transactions)
{
    /// <summary>MG6 R34: Fineract's sub-status of the account, such as <c>blockDebit</c>, or null when it has none.</summary>
    public string? SubStatus { get; init; }

    /// <summary>The account as a refusal names it.</summary>
    public string Named => ExternalId is { } number ? $"the account {number}" : "an account with no account number";
}

/// <summary>LG5 R14: a GL account as <c>GET /glaccounts</c> gives it: its <c>glCode</c> and its type.</summary>
public sealed record ReportedGlAccount(string GlCode, GlAccountType Type);

/// <summary>LG5 R14: a row of Fineract's report <c>Trial Balance Table</c>: its <c>glcode</c> and its two figures, one of them null.</summary>
public sealed record TrialBalanceRow(string GlCode, decimal? Debit, decimal? Credit);

/// <summary>
/// LG5 R15: the latest journal entry of a GL account dated up to the date the report is as at, with its running
/// balance, or null when its <c>runningBalanceComputed</c> is not true. A GL account with no such entry has none.
/// </summary>
public sealed record LatestEntry(string GlCode, decimal? RunningBalance);

/// <summary>LG5 R1: what the report is made of, as Fineract answered it, and nothing else.</summary>
public sealed record ReportFigures(
    DateOnly AsAt,
    IReadOnlyList<ReportedCustomer> Customers,
    IReadOnlyList<ReportedAccount> Accounts,
    IReadOnlyList<ReportedGlAccount> GlAccounts,
    IReadOnlyList<TrialBalanceRow> TrialBalance,
    IReadOnlyList<LatestEntry> LatestEntries);
