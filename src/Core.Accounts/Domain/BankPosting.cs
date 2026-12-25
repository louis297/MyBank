using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// One of the bank's own postings to an account (PE2 R11), of two lines: the account on one side, and a GL account on the other. It counts from its
/// booking date.
/// </summary>
public sealed record BankPosting
{
    private BankPosting(PostingReference reference, PostingKind kind, AccountId account, Side side, Money amount, GlAccountNumber otherSide) =>
        (Reference, Kind, Account, Side, Amount, OtherSide) = (reference, kind, account, side, amount, otherSide);

    public PostingReference Reference { get; }

    /// <summary>What it is. Never a movement: that is what someone asked for.</summary>
    public PostingKind Kind { get; }

    public AccountId Account { get; }

    /// <summary>The side of the line that names the account: a credit brings it money, and a debit takes money from it.</summary>
    public Side Side { get; }

    public Money Amount { get; }

    /// <summary>The GL account of the other line. No account stands under it.</summary>
    public GlAccountNumber OtherSide { get; }

    /// <summary>The bank posting. Throws for a movement, and for money that is not above zero.</summary>
    public static BankPosting Of(PostingReference reference, PostingKind kind, AccountId account, Side side, Money amount, GlAccountNumber otherSide)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(otherSide);
        if (kind == PostingKind.Movement)
        {
            throw new ArgumentException("A bank posting is no movement.", nameof(kind));
        }

        return amount > Money.Zero(amount.Currency)
            ? new BankPosting(reference, kind, account, side, amount, otherSide)
            : throw new ArgumentException("A bank posting is of money above zero.", nameof(amount));
    }

    /// <summary>
    /// The one reason of the bank's business to refuse it, or null when there is none. No hold, no account freeze and no dormant state stands in its
    /// way, and a debit is not checked against what the account has available: the bank books what it owes, and what it withholds from that.
    /// </summary>
    /// <param name="found">The account, or null when none has the id.</param>
    public BankPostingRefusal? ReasonToRefuse(FoundAccount? found) => throw new NotImplementedException();

    /// <summary>Its two lines, as those of a credit and of a debit are (CL7 R12): a debit, and then a credit.</summary>
    /// <param name="found">The account that it names, with the balance that its line follows.</param>
    public IReadOnlyList<PostingLine> Lines(FoundAccount found) => throw new NotImplementedException();
}
