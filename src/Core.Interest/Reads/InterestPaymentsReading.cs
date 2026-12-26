using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Platform;

namespace MyBank.Core.Interest.Reads;

/// <summary>A page of the interest payments of an account (PE2 R29).</summary>
/// <param name="Number">Its account number.</param>
/// <param name="Payments">The interest payments, in the order of their ids.</param>
/// <param name="More">Whether the account has one with a higher id than the last of the page.</param>
public sealed record InterestPaymentPage(AccountNumber Number, IReadOnlyList<InterestPayment> Payments, bool More);

/// <summary>
/// The read of the interest payments of an account, in pages, each with the tax that was withheld from it (PE2 R29, PE4 R20). It takes no lock, changes nothing, and is answered whatever the state of the business
/// date.
/// </summary>
public sealed class InterestPaymentsReading(ModuleContexts<InterestDbContext> contexts, AccountReading accounts)
{
    /// <summary>How many interest payments are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The interest payments of the account with a higher id than the one given, 100 at most, or null when no account has the number.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="after">The interest payment id to read after, or 0 to read from the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<InterestPaymentPage?> Read(AccountNumber account, long after, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        if (await accounts.Read(account, cancellationToken) is not { Id.Value: var id })
        {
            return null;
        }

        // One more than a page holds says whether there are more.
        await using var context = contexts.Create();
        var rows = await context.InterestPayments.AsNoTracking()
            .Where(row => row.AccountId == id && row.InterestPaymentId > after)
            .OrderBy(row => row.InterestPaymentId)
            .Take(AtMost + 1)
            .LeftJoin(context.Withholdings.AsNoTracking(), row => row.InterestPaymentId, tax => tax.InterestPaymentId, (row, tax) => new { Payment = row, Withholding = tax })
            .OrderBy(row => row.Payment.InterestPaymentId)
            .ToListAsync(cancellationToken);
        return new InterestPaymentPage(account, [.. rows.Take(AtMost).Select(row => InterestPayment.Of(row.Payment, row.Withholding))], rows.Count > AtMost);
    }
}
