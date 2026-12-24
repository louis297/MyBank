using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>A hold that is in place (CL5 R10).</summary>
/// <param name="Id">Its hold id.</param>
/// <param name="Money">The money that it sets aside.</param>
/// <param name="Reason">Why, in the words of who asked.</param>
/// <param name="PlacedOn">The business date on which it was placed.</param>
/// <param name="PlacedBy">Who placed it.</param>
/// <param name="PlacedAt">The system time at which it was placed.</param>
public sealed record HoldInPlace(HoldId Id, Money Money, StatedReason Reason, BusinessDate PlacedOn, string PlacedBy, DateTimeOffset PlacedAt);

/// <summary>An account with its holds in place, as they are at one moment (CL5 R20).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Balance">Its balance, whose amount on hold is what the holds add up to.</param>
/// <param name="Holds">Every hold in place, in the order of the hold ids.</param>
public sealed record AccountWithHolds(AccountNumber Number, Currency Currency, AccountBalance Balance, IReadOnlyList<HoldInPlace> Holds);

/// <summary>
/// The read of the holds of an account that are in place (CL5 R20). It reads in one picture, so that the holds add up to the amount on hold.
/// It takes no lock and waits for none, changes nothing, and is answered whatever the state of the business date and of the account.
/// </summary>
public sealed class AccountHoldsReading(ModuleTransactions transactions)
{
    /// <summary>The account with its holds in place, or null when none has the number.</summary>
    /// <param name="number">An account number that the account number rule has read.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<AccountWithHolds?> Read(AccountNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        return await transactions.Picture(
            async (transaction, token) =>
            {
                await using var context = transaction.AccountsContext();
                if (await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value, token) is not { } account)
                {
                    return null;
                }

                var balance = await context.AccountBalances.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == account.AccountId, token)
                    ?? throw new InvalidOperationException($"The account {number} has no balance row.");
                var holds = await context.Holds.AsNoTracking()
                    .Where(row => row.AccountId == account.AccountId && !context.HoldReleases.Any(release => release.HoldId == row.HoldId))
                    .OrderBy(row => row.HoldId)
                    .ToListAsync(token);
                return new AccountWithHolds(number, account.Currency, balance.Balance(), holds.ConvertAll(row => row.InPlace()));
            },
            cancellationToken);
    }
}
