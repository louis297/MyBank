using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// The balance of an account, and what else the account is now, as Core.Accounts keeps it beside the ledger (CL7 R8, CL5 R5, PE5 R5). Whatever a
/// posting, a hold, an account freeze or a change of state decides by is here.
/// </summary>
public sealed record AccountBalance
{
    private AccountBalance(Money kept, long lastLineNumber, BusinessDate unusedSince) =>
        (Kept, LastLineNumber, OnHold, UnusedSince) = (kept, lastLineNumber, Money.Zero(kept.Currency), unusedSince);

    /// <summary>The kept balance: the credits less the debits of every line that names the account. It may be below zero.</summary>
    public Money Kept { get; private init; }

    /// <summary>The line number of the last of those lines, and 0 for an account that no line names.</summary>
    public long LastLineNumber { get; private init; }

    /// <summary>The amount on hold: the sum of the money of the holds that are in place, in the currency of the account. Never below zero.</summary>
    public Money OnHold { get; private init; }

    public AccountState State { get; private init; }

    /// <summary>The account freeze in place, or null.</summary>
    public AccountFreezeInPlace? Freeze { get; private init; }

    /// <summary>
    /// The business date since which the account is unused (PE5 R5): the latest of its opening date, the booking date of its last credit, debit or
    /// transfer, and the business date on which it was last made open again. For an account that was taken on, the day that it brought stands in the place of its
    /// opening date (MG3 R18). It never moves back.
    /// </summary>
    public BusinessDate UnusedSince { get; private init; }

    /// <summary>What a debit and a hold are checked against (CL5 R5): the kept balance less the amount on hold. A reversal may leave it below zero.</summary>
    public Money Available => Kept - OnHold;

    /// <summary>The balance of an open account with nothing on hold and no account freeze.</summary>
    public static AccountBalance Of(Money kept, long lastLineNumber, BusinessDate unusedSince)
    {
        ArgumentNullException.ThrowIfNull(kept);
        ArgumentOutOfRangeException.ThrowIfNegative(lastLineNumber);
        return new AccountBalance(kept, lastLineNumber, unusedSince);
    }

    /// <summary>What a balance row holds.</summary>
    public static AccountBalance Of(Money kept, long lastLineNumber, Money onHold, AccountState state, AccountFreezeInPlace? freeze, BusinessDate unusedSince)
    {
        ArgumentNullException.ThrowIfNull(kept);
        ArgumentNullException.ThrowIfNull(onHold);
        if (onHold.Currency != kept.Currency)
        {
            throw new ArgumentException($"An amount on hold in {onHold.Currency} is not of a balance that is kept in {kept.Currency}.", nameof(onHold));
        }

        return Of(kept, lastLineNumber, unusedSince) with { OnHold = NotBelowZero(onHold), State = state, Freeze = freeze };
    }

    /// <summary>With a hold more in place (CL5 R11): its money is on hold too.</summary>
    public AccountBalance WithHold(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return this with { OnHold = OnHold + money };
    }

    /// <summary>With one of its holds released (CL5 R12). Throws when so much is not on hold, which is a mistake of the caller.</summary>
    public AccountBalance WithoutHold(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return this with { OnHold = NotBelowZero(OnHold - money) };
    }

    /// <summary>With an account freeze in place (CL5 R14).</summary>
    public AccountBalance WithFreeze(AccountFreezeInPlace freeze)
    {
        ArgumentNullException.ThrowIfNull(freeze);
        return this with { Freeze = freeze };
    }

    /// <summary>With its account freeze lifted (CL5 R15).</summary>
    public AccountBalance WithoutFreeze() => this with { Freeze = null };

    /// <summary>
    /// In another state from a business date on (CL5 R17). An account that is made open is unused since that date (PE5 R5). Throws when the state that it
    /// is in cannot be left for that one, which is a mistake of the caller.
    /// </summary>
    public AccountBalance InState(AccountState state, BusinessDate on)
    {
        if (!State.CanBecome(state))
        {
            throw new ArgumentException($"An account that is {State.Word()} does not become {state.Word()}.", nameof(state));
        }

        var changed = this with { State = state };
        return state == AccountState.Open ? changed.UnusedFrom(on) : changed;
    }

    /// <summary>The balance on a value date (CL4 R12): the credits less the debits of the lines that count by then. It may be below zero.</summary>
    public static Money OnAValueDate(AccountSums sums)
    {
        ArgumentNullException.ThrowIfNull(sums);
        return sums.Credits - sums.Debits;
    }

    /// <summary>The balance of an account that was opened on this business date: no money, no line, open, with nothing on hold and no account freeze, and unused since that date.</summary>
    public static AccountBalance OfANewAccount(Currency currency, BusinessDate openedOn) => Of(Money.Zero(currency), 0, openedOn);

    /// <summary>
    /// The balance of an account that is taken on (MG3 R16 to R18): what its opening posting gives it, or nothing when it has none, open, with what it brings on hold
    /// and its account freeze, and unused since the day that it brings.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="currency">Its currency.</param>
    /// <param name="opening">The lines of its opening posting, or none.</param>
    /// <param name="onHold">The sum of the money of the holds that it brings.</param>
    /// <param name="freeze">The account freeze that it brings, as it was placed, or null.</param>
    /// <param name="unusedSince">The day that it brings.</param>
    public static AccountBalance OfAnAccountTakenOn(
        AccountId account, Currency currency, IReadOnlyList<PostingLine> opening, Money onHold, AccountFreezeInPlace? freeze, BusinessDate unusedSince) =>
        Of(Money.Zero(currency), 0, onHold, AccountState.Open, freeze, unusedSince).After(account, opening);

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
    /// account, and the last line number that those lines took. Nothing else moves. A posting that does not name the account leaves it as it is.
    /// </summary>
    /// <param name="account">The account that the balance is of.</param>
    /// <param name="lines">The lines of the posting.</param>
    public AccountBalance After(AccountId account, IReadOnlyList<PostingLine> lines)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(lines);
        return lines.Where(line => line.Account == account).Aggregate(
            this,
            (balance, line) => balance with
            {
                Kept = line.Side == Side.Credit ? balance.Kept + line.Amount : balance.Kept - line.Amount,
                LastLineNumber = line.LineNumber!.Value,
            });
    }

    /// <summary>
    /// The balance after a use of the account (PE5 R5), a credit, a debit or a transfer that was booked on this date: the account is unused since that
    /// date. Throws for a date before the one that it holds, which is a mistake of the caller.
    /// </summary>
    public AccountBalance UsedOn(BusinessDate bookingDate) => UnusedFrom(bookingDate);

    /// <summary>With this as the date since which it is unused, which never moves back.</summary>
    private AccountBalance UnusedFrom(BusinessDate date) =>
        date >= UnusedSince
            ? this with { UnusedSince = date }
            : throw new ArgumentOutOfRangeException(nameof(date), date, $"The account is unused since {UnusedSince}, and that date does not move back.");

    private static Money NotBelowZero(Money onHold) =>
        onHold >= Money.Zero(onHold.Currency) ? onHold : throw new ArgumentOutOfRangeException(nameof(onHold), onHold, "An amount on hold is zero or above.");
}
