using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Comparisons;

/// <summary>The comparison of interest (PE2 R30, PE6 R24, MG3 R29), of the books at one moment.</summary>
/// <param name="GlAccounts">Each GL account that a product names as its interest payable, in the order of the GL account numbers.</param>
/// <param name="DifferingAccounts">The number of the accounts, not closed, whose accrued interest is not the sum of their accruals and interest adjustments since it last started again, at an interest payment or at a write-off.</param>
/// <param name="DifferingAccountNumbers">Their account numbers, in the order of the account ids, <see cref="AtMost"/> at most.</param>
public sealed record InterestComparison(IReadOnlyList<GlAccountInterest> GlAccounts, int DifferingAccounts, IReadOnlyList<AccountNumber> DifferingAccountNumbers)
{
    /// <summary>How many of the accounts that differ are given at most.</summary>
    public const int AtMost = 100;

    /// <summary>Whether every GL account agrees and no account differs.</summary>
    public bool Agrees => DifferingAccounts == 0 && GlAccounts.All(account => account.Agrees);
}

/// <summary>
/// The comparison of what the GL owes as interest with what the accounts have accrued (PE2 R30, PE6 R24, ADR 0009 point 43). It takes no lock and changes nothing, and is
/// answered whatever the state of the business date. What it needs of the other core projects it reads through them, in the same picture as its own tables.
/// </summary>
public sealed class InterestComparing(ModuleTransactions transactions, ProductReading products, AccountsWithProductsReading accounts, GlAccountBalances balances)
{
    /// <summary>The comparison, in one picture.</summary>
    public Task<InterestComparison> Compare(CancellationToken cancellationToken) => transactions.Picture(Compare, cancellationToken);

    /// <summary>The comparison in a picture of its caller, as part of it.</summary>
    public async Task<InterestComparison> Compare(ModuleTransaction picture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var payableOf = (await products.Read(picture, cancellationToken))
            .Where(product => product.InterestGlAccounts is not null)
            .ToDictionary(product => product.Code, product => product.InterestGlAccounts!.Payable);
        var (kept, sums) = await Accrued(picture, cancellationToken);
        var accruedOf = payableOf.Values.Distinct().ToDictionary(payable => payable, _ => new List<UnroundedAmount>());
        var differing = new List<AccountNumber>();
        await foreach (var account in EveryAccount(picture, cancellationToken))
        {
            var accrued = kept.TryGetValue(account.Id.Value, out var its) ? its : UnroundedAmount.Zero(account.Currency);
            if (account.Product is { } product && payableOf.TryGetValue(product, out var payable))
            {
                accruedOf[payable].Add(accrued);
            }

            if (account.State != AccountState.Closed && accrued.Amount != sums.GetValueOrDefault(account.Id.Value))
            {
                differing.Add(account.Number);
            }
        }

        var compared = new List<GlAccountInterest>();
        foreach (var (payable, accrued) in accruedOf.OrderBy(its => its.Key.Value, StringComparer.Ordinal))
        {
            compared.Add(GlAccountInterest.Of(payable, await BalanceOf(picture, payable, cancellationToken), accrued));
        }

        return new InterestComparison(compared, differing.Count, [.. differing.Take(InterestComparison.AtMost)]);
    }

    /// <summary>The accrued interest that is kept for each account that has an interest row, and what the accruals and the interest adjustments of each add up to since it last started again (PE6 R12), with its opening accrued interest.</summary>
    /// <remarks>An interest payment or a write-off of a date is of the accruals and the interest adjustments before that date. Those of the date itself are made after it.</remarks>
    private static async Task<(Dictionary<long, UnroundedAmount> Kept, Dictionary<long, decimal> Sums)> Accrued(ModuleTransaction picture, CancellationToken cancellationToken)
    {
        await using var context = picture.InterestContext();
        var kept = await context.AccruedInterest.AsNoTracking().ToDictionaryAsync(row => row.AccountId, row => row.Amount, cancellationToken);
        var starts = context.InterestPayments.Select(row => new { row.AccountId, row.BusinessDate }).Concat(context.InterestWriteOffs.Select(row => new { row.AccountId, row.BusinessDate }));
        var sums = await context.Accruals
            .Where(row => !starts.Any(start => start.AccountId == row.AccountId && start.BusinessDate > row.BusinessDate))
            .GroupBy(row => row.AccountId)
            .Select(its => new { its.Key, Sum = its.Sum(row => EF.Property<decimal>(row, "_amount")) })
            .ToDictionaryAsync(its => its.Key, its => its.Sum, cancellationToken);
        var adjusted = await context.InterestAdjustments
            .Where(row => !starts.Any(start => start.AccountId == row.AccountId && start.BusinessDate > row.BusinessDate))
            .GroupBy(row => row.AccountId)
            .Select(its => new { its.Key, Sum = its.Sum(row => EF.Property<decimal>(row, "_amount")) })
            .ToListAsync(cancellationToken);

        // The opening accrued interest counts as an accrual of the day as at, so until the account is paid or written off for the first time (MG3 R22).
        var brought = await context.OpeningAccruedInterest
            .Where(row => !starts.Any(start => start.AccountId == row.AccountId && start.BusinessDate > row.AsAt))
            .Select(row => new { Key = row.AccountId, Sum = EF.Property<decimal>(row, "_amount") })
            .ToListAsync(cancellationToken);
        foreach (var its in adjusted.Concat(brought))
        {
            sums[its.Key] = sums.GetValueOrDefault(its.Key) + its.Sum;
        }

        return (kept, sums);
    }

    /// <summary>Every account, in the order of the account ids.</summary>
    private async IAsyncEnumerable<AccountWithProduct> EveryAccount(ModuleTransaction picture, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IReadOnlyList<AccountWithProduct> page;
        AccountId? after = null;
        do
        {
            page = await accounts.Read(picture, after, AccountsWithProductsReading.LargestPage, cancellationToken);
            foreach (var account in page)
            {
                yield return account;
                after = account.Id;
            }
        }
        while (page.Count == AccountsWithProductsReading.LargestPage);
    }

    private async Task<Money> BalanceOf(ModuleTransaction picture, GlAccountNumber payable, CancellationToken cancellationToken) =>
        await balances.AsTheBooksStand(picture, payable, cancellationToken) is GlAccountBalanceAnswer.Found found
            ? found.Balance
            : throw new InvalidOperationException($"A product names the interest payable {payable}, and the chart does not have it.");
}
