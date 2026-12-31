using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Reads;

/// <summary>What an account that was taken on had earned and had not been paid (MG3 R21).</summary>
/// <param name="Accrued">The opening accrued interest, as it was brought.</param>
/// <param name="AsAt">The day at whose close it was that.</param>
public sealed record OpeningAccrued(UnroundedAmount Accrued, BusinessDate AsAt);

/// <summary>The interest of an account (PE2 R27, MG3 R29).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Product">Its product, or null for an account that was opened before there were any.</param>
/// <param name="Accrued">Its accrued interest: what has accrued since its last interest payment. Zero for an account that has had no accrual.</param>
/// <param name="Rounded">What that rounds to, which is what an interest payment would pay now, when it is above zero.</param>
/// <param name="AccruedThrough">The business date of its last accrual, or null when it has had none. The day as at, for one that was taken on and has had none.</param>
public sealed record AccountInterest(AccountNumber Number, ProductCode? Product, UnroundedAmount Accrued, Money Rounded, BusinessDate? AccruedThrough)
{
    /// <summary>What it was taken on with, or null when it has no opening accrued interest.</summary>
    public OpeningAccrued? Opening { get; init; }
}

/// <summary>The read of the interest of an account (PE2 R27). It takes no lock, changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class InterestReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>The interest of the account, or null when none has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountInterest?> Read(AccountNumber account, CancellationToken cancellationToken)
    {
        if (await accounts.Read(account, cancellationToken) is not { Id.Value: var id } found)
        {
            return null;
        }

        await using var context = contexts.Create();
        var row = await context.AccruedInterest.AsNoTracking().SingleOrDefaultAsync(its => its.AccountId == id, cancellationToken);
        var opening = await context.OpeningAccruedInterest.AsNoTracking().SingleOrDefaultAsync(its => its.AccountId == id, cancellationToken);
        var accrued = row?.Amount ?? UnroundedAmount.Zero(found.Currency);
        return new AccountInterest(found.Number, found.Product, accrued, AccruedMoney.Rounded(accrued), row?.AccruedThrough)
        {
            Opening = opening is null ? null : new OpeningAccrued(opening.Amount, opening.AsAt),
        };
    }
}
