using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>An interest adjustment (PE6 R11): what the close of a business date changed of the interest that an account had earned before it.</summary>
/// <param name="Date">The business date on which the back-dated lines were booked.</param>
/// <param name="Amount">The sum of the amounts of its days. It may be below zero.</param>
/// <param name="FirstValueDate">The earliest value date among the back-dated lines.</param>
public sealed record InterestAdjustment(BusinessDate Date, UnroundedAmount Amount, BusinessDate FirstValueDate);

/// <summary>A page of the interest adjustments of an account (PE6 R21).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Adjustments">The interest adjustments, in the order of their dates.</param>
/// <param name="More">Whether the account has one of a later date than the last of the page.</param>
public sealed record InterestAdjustmentPage(AccountNumber Number, IReadOnlyList<InterestAdjustment> Adjustments, bool More);

/// <summary>
/// The read of the interest adjustments of an account, in pages (PE6 R21). It takes no lock, changes nothing, and is answered whatever the state of the business
/// date.
/// </summary>
public sealed class InterestAdjustmentsReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>How many interest adjustments are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The interest adjustments of the account from a business date on, 100 at most, or null when no account has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="from">The first date whose interest adjustment is given. It need not be one that the core has had.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<InterestAdjustmentPage?> Read(AccountNumber account, BusinessDate from, CancellationToken cancellationToken)
    {
        if (await accounts.Read(account, cancellationToken) is not { Id.Value: var id })
        {
            return null;
        }

        // One more than a page holds says whether there are more.
        await using var context = contexts.Create();
        var rows = await context.InterestAdjustments.AsNoTracking()
            .Where(row => row.AccountId == id && row.BusinessDate >= from)
            .OrderBy(row => row.BusinessDate)
            .Take(AtMost + 1)
            .ToListAsync(cancellationToken);
        return new InterestAdjustmentPage(
            account, [.. rows.Take(AtMost).Select(row => new InterestAdjustment(row.BusinessDate, row.Amount, row.FirstValueDate))], rows.Count > AtMost);
    }
}
