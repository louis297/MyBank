using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>An adjusted day (PE6 R11): what an interest adjustment changed of the interest of one day.</summary>
/// <param name="Date">The day.</param>
/// <param name="BalanceBefore">The balance as it was.</param>
/// <param name="BalanceAfter">The balance as it is.</param>
/// <param name="RateSet">The number of the rate set of the account's product that held on the day.</param>
/// <param name="Amount">What the day's interest changed by. It may be below zero.</param>
public sealed record AdjustedDay(BusinessDate Date, Money BalanceBefore, Money BalanceAfter, RateSetNumber RateSet, UnroundedAmount Amount);

/// <summary>What the read of the days of an interest adjustment gives (PE6 R22).</summary>
public abstract record AdjustedDaysAnswer
{
    private AdjustedDaysAnswer()
    {
    }

    /// <summary>A page of the days.</summary>
    /// <param name="Number">The account number.</param>
    /// <param name="BusinessDate">The business date of the interest adjustment.</param>
    /// <param name="Days">The adjusted days, in the order of their dates.</param>
    /// <param name="More">Whether the interest adjustment has a day after the last of the page.</param>
    public sealed record Page(AccountNumber Number, BusinessDate BusinessDate, IReadOnlyList<AdjustedDay> Days, bool More) : AdjustedDaysAnswer;

    /// <summary>The account has no interest adjustment of the business date.</summary>
    public sealed record NoAdjustment : AdjustedDaysAnswer;

    /// <summary>No account has the number.</summary>
    public sealed record UnknownAccount : AdjustedDaysAnswer;
}

/// <summary>
/// The read of the days of an interest adjustment, in pages (PE6 R22). It takes no lock, changes nothing, and is answered whatever the state of the business
/// date.
/// </summary>
public sealed class AdjustedDaysReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>How many days are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The adjusted days of an interest adjustment from a date on, 100 at most.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="businessDate">The business date of the interest adjustment.</param>
    /// <param name="from">The first day that is given.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AdjustedDaysAnswer> Read(AccountNumber account, BusinessDate businessDate, BusinessDate from, CancellationToken cancellationToken)
    {
        if (await accounts.Read(account, cancellationToken) is not { Id.Value: var id })
        {
            return new AdjustedDaysAnswer.UnknownAccount();
        }

        await using var context = contexts.Create();
        if (!await context.InterestAdjustments.AnyAsync(row => row.AccountId == id && row.BusinessDate == businessDate, cancellationToken))
        {
            return new AdjustedDaysAnswer.NoAdjustment();
        }

        // One more than a page holds says whether there are more.
        var rows = await context.InterestAdjustmentDays.AsNoTracking()
            .Where(row => row.AccountId == id && row.BusinessDate == businessDate && row.AccrualDate >= from)
            .OrderBy(row => row.AccrualDate)
            .Take(AtMost + 1)
            .ToListAsync(cancellationToken);
        var days = rows.Take(AtMost).Select(row => new AdjustedDay(row.AccrualDate, row.BalanceBefore, row.BalanceAfter, RateSetNumber.Of(row.RateSetNumber), row.Amount));
        return new AdjustedDaysAnswer.Page(account, businessDate, [.. days], rows.Count > AtMost);
    }
}
