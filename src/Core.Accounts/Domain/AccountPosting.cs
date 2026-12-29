using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// An account posting that is asked for (CL7 R11, CL4 R8): money that leaves one side and goes to the other. A side is an account, or the one GL
/// account that the caller names, the other side of a credit or a debit.
/// </summary>
public sealed record AccountPosting
{
    private AccountPosting(string word, AccountNumber? from, AccountNumber? to, GlAccountNumber? otherSide, Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        (Word, From, To, OtherSide) = (word, from, to, otherSide);
        Amount = amount > Money.Zero(amount.Currency) ? amount : throw new ArgumentException("An account posting is of money above zero.", nameof(amount));
    }

    /// <summary>The word for the use case, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The account that the money leaves, or none for a credit.</summary>
    public AccountNumber? From { get; }

    /// <summary>The account that the money goes to, or none for a debit.</summary>
    public AccountNumber? To { get; }

    /// <summary>The GL account of the side that is no account, or none for a transfer.</summary>
    public GlAccountNumber? OtherSide { get; }

    public Money Amount { get; }

    /// <summary>The value date as asked, one for every account that it names, or none: then it counts from the business date.</summary>
    public BusinessDate? ValueDate { get; init; }

    /// <summary>The accounts that it names, in the order in which they are looked at (R14).</summary>
    public IReadOnlyList<AccountNumber> Accounts => [.. new[] { From, To }.OfType<AccountNumber>()];

    /// <summary>Money for an account, from the other side. Throws when the money is not above zero.</summary>
    public static AccountPosting Credit(AccountNumber account, Money amount, GlAccountNumber otherSide)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(otherSide);
        return new("credit", from: null, account, otherSide, amount);
    }

    /// <summary>Money from an account, to the other side. Throws when the money is not above zero.</summary>
    public static AccountPosting Debit(AccountNumber account, Money amount, GlAccountNumber otherSide)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(otherSide);
        return new("debit", account, to: null, otherSide, amount);
    }

    /// <summary>Money from one account to another. Throws when the money is not above zero. That the two are one is a reason to refuse it.</summary>
    public static AccountPosting Transfer(AccountNumber from, AccountNumber to, Money amount)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        return new("transfer", from, to, otherSide: null, amount);
    }

    /// <summary>
    /// The first reason of the bank's business to refuse it on a business date (CL7 R14), or null when there is none. The last to be looked for is that an account is unused
    /// since a later date than that (PE5 R5): the posting would be a use of it, and would move that date back.
    /// </summary>
    /// <param name="found">Those of the accounts that are there, by their numbers.</param>
    /// <param name="businessDate">The business date, which is the booking date of the posting.</param>
    public AccountPostingRefusal? ReasonToRefuse(IReadOnlyDictionary<AccountNumber, FoundAccount> found, BusinessDate businessDate)
    {
        if (ReasonToRefuse(found) is { } reason)
        {
            return reason;
        }

        return Accounts.FirstOrDefault(number => found[number].Balance.UnusedSince > businessDate) is { } later
            ? new AccountPostingRefusal.UnusedSinceLaterDate(later, found[later].Balance.UnusedSince)
            : null;
    }

    /// <summary>
    /// The first reason of the bank's business to refuse it on any business date (CL7 R14, CL4 R9, CL5 R7), or null when there is none. It says nothing of the other side,
    /// which is the ledger's to judge.
    /// </summary>
    /// <param name="found">Those of the accounts that are there, by their numbers.</param>
    public AccountPostingRefusal? ReasonToRefuse(IReadOnlyDictionary<AccountNumber, FoundAccount> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (Accounts.FirstOrDefault(number => !found.ContainsKey(number)) is { } nobodys)
        {
            return new AccountPostingRefusal.UnknownAccount(nobodys);
        }

        if (From is not null && From == To)
        {
            return new AccountPostingRefusal.SameAccount();
        }

        if (Accounts.Select(number => found[number].Account).FirstOrDefault(account => account.Currency != Amount.Currency) is { } inAnother)
        {
            return new AccountPostingRefusal.WrongCurrency(inAnother.Number, inAnother.Currency);
        }

        if (Accounts.Select(number => found[number].Account).FirstOrDefault(account => ValueDate < account.OpenedOn) is { } notOpen)
        {
            return new AccountPostingRefusal.ValueDateBeforeOpening(notOpen.Number, notOpen.OpenedOn);
        }

        if (Accounts.FirstOrDefault(number => found[number].Balance.State == AccountState.Closed) is { } closed)
        {
            return new AccountPostingRefusal.AccountClosed(closed);
        }

        if (Accounts.FirstOrDefault(number => found[number].Balance.Freeze is { } freeze && IsStoppedBy(freeze.Blocks, number)) is { } frozen)
        {
            var (freeze, blocks) = found[frozen].Balance.Freeze!;
            return new AccountPostingRefusal.AccountFrozen(frozen, freeze, blocks);
        }

        if (From is null)
        {
            return null;
        }

        var balance = found[From].Balance;
        if (balance.State == AccountState.Dormant)
        {
            return new AccountPostingRefusal.AccountDormant(From);
        }

        return balance.Covers(Amount) ? null : new AccountPostingRefusal.InsufficientFunds(balance.Available);
    }

    /// <summary>
    /// The first reason of the bank's business to refuse the reversal of a posting, or null when there is none: the posting is no movement but one of
    /// the bank's own (PE2 R12), or an account that a line of it names is closed (CL5 R8). An account freeze and a dormant account do not stand in the way of one, and what is available is not
    /// looked at: a reversal corrects the bank's own books.
    /// </summary>
    /// <param name="kind">The kind of the posting to reverse.</param>
    /// <param name="named">The accounts that the lines of the posting to reverse name, in the order of the places.</param>
    public static AccountPostingRefusal? ReasonToRefuseAReversal(PostingKind kind, IEnumerable<FoundAccount> named)
    {
        ArgumentNullException.ThrowIfNull(named);
        if (kind != PostingKind.Movement)
        {
            return new AccountPostingRefusal.NotAMovement(kind);
        }

        return named.FirstOrDefault(its => its.Balance.State == AccountState.Closed) is { } closed ? new AccountPostingRefusal.AccountClosed(closed.Account.Number) : null;
    }

    /// <summary>Whether an account freeze on one of its accounts stands in its way: the money leaves that account, or comes into it.</summary>
    private bool IsStoppedBy(FreezeBlocks blocks, AccountNumber number) => number == From ? blocks.StopsMoneyThatLeaves() : blocks.StopsMoneyThatComesIn();

    /// <summary>
    /// Its two lines (R12): a debit of the side that the money leaves, and then a credit of the side that it goes to, with the line
    /// numbers that the lines of its accounts take (R10). Every account that it names is there.
    /// </summary>
    public IReadOnlyList<PostingLine> Lines(IReadOnlyDictionary<AccountNumber, FoundAccount> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        AccountNumber?[] sides = [From, To];
        var named = sides.Select(number => number is null ? null : found[number].Account.Id).ToList();
        return [Line(1, Side.Debit), Line(2, Side.Credit)];

        PostingLine Line(int place, Side side)
        {
            if (sides[place - 1] is not { } number)
            {
                return PostingLine.Of(OtherSide!, side, Amount);
            }

            var (account, balance) = found[number];
            return PostingLine.Of(account.GlAccount, side, Amount, account.Id, balance.NextLineNumbers(account.Id, named)[place]);
        }
    }
}
