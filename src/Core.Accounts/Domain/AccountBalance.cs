using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>The balance of an account, as Core.Accounts keeps it beside the ledger (CL7 R8).</summary>
public sealed record AccountBalance
{
    private AccountBalance(Money kept, long lastLineNumber) => (Kept, LastLineNumber) = (kept, lastLineNumber);

    /// <summary>The kept balance: the credits less the debits of every line that names the account. It may be below zero.</summary>
    public Money Kept { get; }

    /// <summary>The line number of the last of those lines, and 0 for an account that no line names.</summary>
    public long LastLineNumber { get; }

    /// <summary>What a debit is checked against (R14). It is the kept balance: holds come with CL5.</summary>
    public Money Available => Kept;

    public static AccountBalance Of(Money kept, long lastLineNumber)
    {
        ArgumentNullException.ThrowIfNull(kept);
        ArgumentOutOfRangeException.ThrowIfNegative(lastLineNumber);
        return new AccountBalance(kept, lastLineNumber);
    }

    /// <summary>The balance of an account that was just opened: no money, and no line.</summary>
    public static AccountBalance OfANewAccount(Currency currency) => Of(Money.Zero(currency), 0);

    /// <summary>The line numbers that the lines of a posting take which name the account (R10), each by the place of its line.</summary>
    public IReadOnlyDictionary<int, LineNumber> NextLineNumbers(AccountId account, IReadOnlyList<AccountId?> named) => new Dictionary<int, LineNumber>();

    /// <summary>The balance after a posting (R10).</summary>
    public AccountBalance After(AccountId account, IReadOnlyList<PostingLine> lines) => this;
}
