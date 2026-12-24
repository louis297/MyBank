namespace MyBank.Core.Accounts.Domain;

/// <summary>What a proof run found (CL6 R9): how many of each kind of thing did not hold. What differs, and by how much, is read from the books as they stand.</summary>
public sealed record ProofFindings
{
    private ProofFindings(int unbalancedCurrencies, int differingGlAccounts, int differingAccounts) =>
        (UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts) = (unbalancedCurrencies, differingGlAccounts, differingAccounts);

    /// <summary>The number of the currencies of the trial balance that are not balanced.</summary>
    public int UnbalancedCurrencies { get; }

    /// <summary>The number of the GL accounts of the comparison that do not agree.</summary>
    public int DifferingGlAccounts { get; }

    /// <summary>The number of all the accounts that differ.</summary>
    public int DifferingAccounts { get; }

    /// <summary>What the proof run says of the books: they agree exactly when the three counts are zero.</summary>
    public ProvedBooks Books => (UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts) == (0, 0, 0) ? ProvedBooks.Agree : ProvedBooks.Differ;

    /// <summary>The three counts. Throws when one is below zero.</summary>
    public static ProofFindings Of(int unbalancedCurrencies, int differingGlAccounts, int differingAccounts)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(unbalancedCurrencies);
        ArgumentOutOfRangeException.ThrowIfNegative(differingGlAccounts);
        ArgumentOutOfRangeException.ThrowIfNegative(differingAccounts);
        return new ProofFindings(unbalancedCurrencies, differingGlAccounts, differingAccounts);
    }
}
