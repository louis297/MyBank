using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A change of the state of an account (CL5 R16). Its request id is told to nobody.</summary>
/// <param name="Id">Its id.</param>
/// <param name="From">The state that the account left.</param>
/// <param name="To">The state that it went to.</param>
/// <param name="Reason">Why, in the words of who asked.</param>
/// <param name="ChangedOn">The business date of the change.</param>
/// <param name="ChangedBy">Who asked for it: an operator, or <c>eod</c>.</param>
/// <param name="ChangedAt">The system time of the change.</param>
public sealed record AccountStateChange(
    AccountStateChangeId Id, AccountState From, AccountState To, StatedReason Reason, BusinessDate ChangedOn, string ChangedBy, DateTimeOffset ChangedAt);

/// <summary>A page of the changes of state of an account (PE5 R14).</summary>
/// <param name="Changes">The changes, in the order of their ids.</param>
/// <param name="More">Whether the account has one with a higher id than the last of the page.</param>
public sealed record AccountStateChangePage(IReadOnlyList<AccountStateChange> Changes, bool More);

/// <summary>
/// The read of the changes of state of an account, in pages (PE5 R14). It takes no lock and changes nothing, and is answered whatever the state of the
/// business date and of the account.
/// </summary>
public sealed class AccountStateChangesReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>How many changes are given at most.</summary>
    public const int AtMost = 100;

    /// <summary>The changes of an account with a higher id than the one given, or null when no account has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="after">The id of a change of state to read after, or 0 to read from the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountStateChangePage?> Read(AccountNumber number, long after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        await using var context = contexts.Create();
        if (await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value, cancellationToken) is not { AccountId: var id })
        {
            return null;
        }

        // One more than a page holds says whether there are more. An account and its changes are never taken away, so the two statements need no picture.
        var rows = await context.AccountStateChanges.AsNoTracking()
            .Where(row => row.AccountId == id && row.AccountStateChangeId > after)
            .OrderBy(row => row.AccountStateChangeId)
            .Take(AtMost + 1)
            .ToListAsync(cancellationToken);
        return new AccountStateChangePage([.. rows.Take(AtMost).Select(row => row.Change())], rows.Count > AtMost);
    }
}
