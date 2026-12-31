namespace MyBank.Migration.Domain;

/// <summary>
/// MG9 R22: the control totals of a package: what the legacy bank's own control report said, copied figure for figure. The numbers of products, of GL
/// accounts and of currencies are the bank's, as the control file writes them.
/// </summary>
internal sealed record ControlTotals
{
    public required NumbersTotal Customers { get; init; }

    /// <summary>The customers of whom the legacy bank holds a text as a tax number.</summary>
    public required int TaxNumbersHeld { get; init; }

    public required NumbersTotal Accounts { get; init; }

    public required IReadOnlyList<AccountsInUseTotal> AccountsInUse { get; init; }

    public required IReadOnlyList<BlocksTotal> Blocks { get; init; }

    public required IReadOnlyList<AccountsAmountTotal> Balances { get; init; }

    public required IReadOnlyList<AccountsAmountTotal> OnHold { get; init; }

    public required IReadOnlyList<AmountTotal> InterestNotPosted { get; init; }

    public required IReadOnlyList<GlBalanceTotal> GlBalances { get; init; }

    public required IReadOnlyList<TrialBalanceTotal> TrialBalance { get; init; }
}

/// <summary>How many there are, and the SHA-256 of their numbers, each followed by a line feed, in ordinal order (LG5 R18).</summary>
internal sealed record NumbersTotal(int Count, string Sha256);

internal sealed record AccountsInUseTotal(string ProductCode, string Currency, int Count);

/// <param name="Blocks"><c>debits</c>, <c>allActivity</c> or <c>credits</c>.</param>
/// <param name="Count">The accounts that are blocked so.</param>
internal sealed record BlocksTotal(string Blocks, int Count);

internal sealed record AccountsAmountTotal(string Currency, int Accounts, decimal Amount);

internal sealed record AmountTotal(string Currency, decimal Amount);

/// <param name="GlAccountNumber">The number of the GL account in the bank.</param>
/// <param name="Side"><c>debit</c> or <c>credit</c>: the side that the amount is on.</param>
/// <param name="Amount">The balance on that side, below zero when it lies on the other.</param>
internal sealed record GlBalanceTotal(string GlAccountNumber, string Side, decimal Amount);

internal sealed record TrialBalanceTotal(string Currency, decimal Debits, decimal Credits);
