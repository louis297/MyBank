using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// Why the ledger refuses a posting or a reversal (ADR 0008 point 47, CL3 R14, R15 and R19): a reason of bookkeeping, with what was found. None is about a
/// customer. A refusal writes nothing, so it uses no posting reference up.
/// </summary>
public abstract record RefusalReason
{
    private RefusalReason(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>The posting has fewer than two lines.</summary>
    public sealed record TooFewLines() : RefusalReason("tooFewLines");

    /// <summary>In these currencies, in the order of their codes, the debits do not add up to the credits.</summary>
    public sealed record Unbalanced(IReadOnlyList<Currency> Currencies) : RefusalReason("unbalanced")
    {
        public bool Equals(Unbalanced? other) => other is not null && Currencies.SequenceEqual(other.Currencies);

        public override int GetHashCode() => Currencies.Count;
    }

    /// <summary>The value date as asked is after the business date, which is given (CL4 R3).</summary>
    public sealed record ValueDateAfterBusinessDate(BusinessDate BusinessDate) : RefusalReason("valueDateAfterBusinessDate");

    /// <summary>The value date as asked is before the first business date, which is given (CL4 R3): the books have no such day.</summary>
    public sealed record ValueDateBeforeFirstBusinessDate(BusinessDate FirstBusinessDate) : RefusalReason("valueDateBeforeFirstBusinessDate");

    /// <summary>The chart has no GL account with the number that the line at the place gives.</summary>
    public sealed record UnknownGlAccount(int Place, GlAccountNumber GlAccount) : RefusalReason("unknownGlAccount");

    /// <summary>The money of the line at the place is not in the currency of its GL account, which is given.</summary>
    public sealed record WrongCurrency(int Place, Currency Currency) : RefusalReason("wrongCurrency");

    /// <summary>The line at the place names an account, and none stands under its GL account.</summary>
    public sealed record UnexpectedAccount(int Place) : RefusalReason("unexpectedAccount");

    /// <summary>The line at the place names no account, and accounts stand under its GL account.</summary>
    public sealed record MissingAccount(int Place) : RefusalReason("missingAccount");

    /// <summary>The posting reference holds a posting with other content (R15), which is given.</summary>
    public sealed record ReferenceUsed(PostingId PostingId) : RefusalReason("referenceUsed");

    /// <summary>No posting has the id of the one to reverse.</summary>
    public sealed record UnknownPosting() : RefusalReason("unknownPosting");

    /// <summary>The posting to reverse is itself a reversal.</summary>
    public sealed record IsAReversal() : RefusalReason("isAReversal");

    /// <summary>The posting to reverse has been reversed, by the posting that is given.</summary>
    public sealed record AlreadyReversed(PostingId ReversedBy) : RefusalReason("alreadyReversed");
}
