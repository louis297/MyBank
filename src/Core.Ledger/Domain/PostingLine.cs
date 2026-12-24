using System.Diagnostics.CodeAnalysis;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// A posting line, as a caller gives it (CL3 R11) and as it is read back (R21): a debit or a credit of money above zero against one GL
/// account and, where accounts stand under it, one account with the line number that the line has there. Its place in the posting is
/// its place among the lines.
/// </summary>
public sealed record PostingLine
{
    private PostingLine(GlAccountNumber glAccount, Side side, Money amount, AccountId? account, LineNumber? lineNumber) =>
        (GlAccount, Side, Amount, Account, LineNumber) = (glAccount, side, amount, account, lineNumber);

    public GlAccountNumber GlAccount { get; }

    public Side Side { get; }

    public Money Amount { get; }

    /// <summary>The account that the line names, or none.</summary>
    public AccountId? Account { get; }

    /// <summary>The line number among the lines of that account, there exactly when there is an account.</summary>
    public LineNumber? LineNumber { get; }

    /// <summary>The line, or false when the amount is not above zero, or when there is an account and no line number, or the other way round.</summary>
    public static bool TryOf(GlAccountNumber glAccount, Side side, Money amount, AccountId? account, LineNumber? lineNumber, [NotNullWhen(true)] out PostingLine? line)
    {
        ArgumentNullException.ThrowIfNull(glAccount);
        ArgumentNullException.ThrowIfNull(amount);
        line = amount > Money.Zero(amount.Currency) && account is null == lineNumber is null ? new PostingLine(glAccount, side, amount, account, lineNumber) : null;
        return line is not null;
    }

    /// <summary>The line. Throws when it is none.</summary>
    public static PostingLine Of(GlAccountNumber glAccount, Side side, Money amount, AccountId? account = null, LineNumber? lineNumber = null) =>
        TryOf(glAccount, side, amount, account, lineNumber, out var line)
            ? line
            : throw new ArgumentException("A line is of an amount above zero, and names an account with its line number or neither.", nameof(amount));
}
