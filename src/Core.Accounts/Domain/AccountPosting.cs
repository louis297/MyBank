using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// An account posting that is asked for (CL7 R11): money that goes to an account.
/// </summary>
public sealed record AccountPosting
{
    private AccountPosting(string word, AccountNumber? to, GlAccountNumber? otherSide, Money amount) =>
        (Word, To, OtherSide, Amount) = (word, to, otherSide, amount);

    /// <summary>The word for the use case, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The account that the money goes to.</summary>
    public AccountNumber? To { get; }

    /// <summary>The GL account of the other line of a credit.</summary>
    public GlAccountNumber? OtherSide { get; }

    public Money Amount { get; }

    /// <summary>The accounts that it names.</summary>
    public IReadOnlyList<AccountNumber> Accounts => [To!];

    /// <summary>Money for an account, from the other side. Throws when the money is not above zero.</summary>
    public static AccountPosting Credit(AccountNumber account, Money amount, GlAccountNumber otherSide)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(otherSide);
        return new("credit", account, otherSide, AboveZero(amount));
    }

    /// <summary>Money from an account, to the other side. Throws when the money is not above zero.</summary>
    public static AccountPosting Debit(AccountNumber account, Money amount, GlAccountNumber otherSide) => Credit(account, amount, otherSide);

    /// <summary>Money from one account to another. Throws when the money is not above zero.</summary>
    public static AccountPosting Transfer(AccountNumber from, AccountNumber to, Money amount) => Credit(to, amount, GlAccountNumber.Of("NONE"));

    /// <summary>
    /// The first reason of the bank's business to refuse it (R14), or null when there is none. It says nothing of the other side, which
    /// is the ledger's to judge.
    /// </summary>
    /// <param name="found">Those of the accounts that are there, by their numbers.</param>
    public AccountPostingRefusal? ReasonToRefuse(IReadOnlyDictionary<AccountNumber, FoundAccount> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (Accounts.FirstOrDefault(number => !found.ContainsKey(number)) is { } nobodys)
        {
            return new AccountPostingRefusal.UnknownAccount(nobodys);
        }

        return Accounts.Select(number => found[number].Account).FirstOrDefault(account => account.Currency != Amount.Currency) is { } inAnother
            ? new AccountPostingRefusal.WrongCurrency(inAnother.Number, inAnother.Currency)
            : null;
    }

    /// <summary>
    /// Its two lines (R12), a debit and then a credit, with the line numbers that the lines of its accounts take (R10). Every account
    /// that it names is there.
    /// </summary>
    public IReadOnlyList<PostingLine> Lines(IReadOnlyDictionary<AccountNumber, FoundAccount> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        AccountNumber?[] sides = [null, To];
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

    private static Money AboveZero(Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return amount > Money.Zero(amount.Currency) ? amount : throw new ArgumentException("An account posting is of money above zero.", nameof(amount));
    }
}
