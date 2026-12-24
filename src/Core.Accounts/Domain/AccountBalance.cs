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

    /// <summary>The balance on a value date (CL4 R12): the credits less the debits of the lines that count by then. It may be below zero.</summary>
    public static Money OnAValueDate(AccountSums sums)
    {
        ArgumentNullException.ThrowIfNull(sums);
        return sums.Credits - sums.Debits;
    }

    /// <summary>The balance of an account that was just opened: no money, and no line.</summary>
    public static AccountBalance OfANewAccount(Currency currency) => Of(Money.Zero(currency), 0);

    /// <summary>Whether the account covers a debit of this money (R14): it is no more than what is available. The money is in the currency of the account.</summary>
    public bool Covers(Money debit)
    {
        ArgumentNullException.ThrowIfNull(debit);
        return debit <= Available;
    }

    /// <summary>
    /// The line numbers that the lines of a posting take which name the account (R10): the numbers after the last, one by one, in the
    /// order of the places. Each is given by the place of its line.
    /// </summary>
    /// <param name="account">The account that the balance is of.</param>
    /// <param name="named">The account that each line of the posting names, or none, in the order of their places.</param>
    public IReadOnlyDictionary<int, LineNumber> NextLineNumbers(AccountId account, IReadOnlyList<AccountId?> named)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(named);
        return named
            .Select((its, at) => (Account: its, Place: at + 1))
            .Where(line => line.Account == account)
            .Select((line, at) => (line.Place, Number: LineNumber.Of(LastLineNumber + at + 1)))
            .ToDictionary(line => line.Place, line => line.Number);
    }

    /// <summary>
    /// The balance after a posting (R10): the kept balance, raised by the credits and lowered by the debits of the lines that name the
    /// account, and the last line number that those lines took. A posting that does not name the account leaves it as it is.
    /// </summary>
    /// <param name="account">The account that the balance is of.</param>
    /// <param name="lines">The lines of the posting.</param>
    public AccountBalance After(AccountId account, IReadOnlyList<PostingLine> lines)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Where(line => line.Account == account).Aggregate(
            this,
            (balance, line) => Of(line.Side == Side.Credit ? balance.Kept + line.Amount : balance.Kept - line.Amount, line.LineNumber!.Value));
    }
}
