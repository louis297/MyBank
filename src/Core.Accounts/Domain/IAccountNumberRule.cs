namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The account number rule (CL2 R9): which texts are account numbers of the bank, and which the core gives a new account. Nothing else
/// knows the parts of an account number, its length or its check. A core has one rule, which is the one that it is composed with. A rule
/// reads nothing and keeps nothing. What it issues, it reads, and calls its own.
/// </summary>
public interface IAccountNumberRule
{
    /// <summary>The account number that the text spells, or null when it spells none.</summary>
    AccountNumber? Read(string? text);

    /// <summary>What the rule gives for its serial at this place.</summary>
    /// <param name="place">A whole number from 0: the count of the series of accounts.</param>
    IssuedAccountNumber Issue(int place);

    /// <summary>
    /// Whether the account number is one of the rule's own serials' (MG3 R11), whatever its other parts are. An account is taken on only with a number that is
    /// not, so that no opening can ever meet it.
    /// </summary>
    /// <param name="number">An account number that the rule has read.</param>
    bool IsOfItsSerials(AccountNumber number);
}

/// <summary>What an account number rule gives for one of its serials (CL2 R9).</summary>
public abstract record IssuedAccountNumber
{
    private IssuedAccountNumber()
    {
    }

    /// <summary>The account number of the serial.</summary>
    public sealed record Issued(AccountNumber Number) : IssuedAccountNumber;

    /// <summary>The serial gives no account number. The next one may.</summary>
    public sealed record NoneForThisSerial : IssuedAccountNumber;

    /// <summary>The rule has no serial at this place, and none after it.</summary>
    public sealed record NoSerialLeft : IssuedAccountNumber;
}
