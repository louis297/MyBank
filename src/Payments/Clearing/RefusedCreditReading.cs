using Microsoft.EntityFrameworkCore;
using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Clearing;

/// <summary>A credit of clearing that the backend refused, as an operator reads it (CH10 R21).</summary>
/// <param name="IsReturn">Whether it is the credit of an outward payment that comes back, and not that of an inward payment.</param>
/// <param name="ParentId">The payment id, or the inward payment id.</param>
/// <param name="AccountNumber">The account that was not credited.</param>
/// <param name="Amount">The amount.</param>
/// <param name="Reason">Why the backend refused it, in the port's words.</param>
/// <param name="RefusedAt">When it was refused.</param>
/// <param name="WindowNumber">The settlement window whose batch it was in.</param>
public sealed record RefusedCredit(bool IsReturn, string ParentId, string AccountNumber, Money Amount, string Reason, DateTimeOffset RefusedAt, int WindowNumber);

/// <summary>The refused credits as an operator reads them (CH10 R21).</summary>
/// <param name="InwardPayments">How many credits of inward payments were refused.</param>
/// <param name="Returns">How many credits of returns were refused.</param>
/// <param name="HeldForCustomers">The sum of the refused credits of returns for each currency, by its code: money that the bank holds for its customers.</param>
/// <param name="Last">Those that were refused last, the last first.</param>
public sealed record RefusedCredits(int InwardPayments, int Returns, IReadOnlyList<Money> HeldForCustomers, IReadOnlyList<RefusedCredit> Last);

/// <summary>Reads the refused credits (CH10 R21), with no lock. It asks no backend and changes nothing.</summary>
public sealed class RefusedCreditReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>How many refused credits are given at most.</summary>
    public const int Most = 100;

    public async Task<RefusedCredits> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var credits = context.ClearingBookings
            .Where(row => row.State == StoreWords.Refused)
            .Join(context.Bookings, row => row.BookingReference, booking => booking.BookingReference, (row, booking) => new { row, booking.PaymentId, booking.InwardPaymentId });

        // The list is read before the numbers. A refused credit stays refused, so the numbers never say less than the list.
        var last = await credits
            .OrderByDescending(credit => credit.row.Since).ThenByDescending(credit => credit.row.BookingReference)
            .Take(Most)
            .Select(credit => new
            {
                credit.row,
                Instruction = context.Instructions.SingleOrDefault(instruction => instruction.PaymentId == credit.PaymentId),
                Inward = context.InwardPayments.SingleOrDefault(inward => inward.InwardPaymentId == credit.InwardPaymentId),
            })
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var inwardPayments = await credits.CountAsync(credit => credit.InwardPaymentId != null, cancellationToken);
        var held = await credits
            .Join(context.Instructions, credit => credit.PaymentId, instruction => instruction.PaymentId, (_, instruction) => instruction)
            .GroupBy(instruction => instruction.Currency)
            .Select(returns => new { Currency = returns.Key, Count = returns.Count(), Sum = returns.Sum(instruction => EF.Property<decimal?>(instruction, "_amount")) })
            .ToListAsync(cancellationToken);
        return new RefusedCredits(
            inwardPayments,
            held.Sum(returns => returns.Count),
            [.. held.Select(returns => Money.Of(returns.Sum!.Value, returns.Currency!)).OrderBy(sum => sum.Currency.Code, StringComparer.Ordinal)],
            [.. last.Select(credit =>
            {
                var (parentId, account, amount) = credit.Inward is { } inward
                    ? (inward.InwardPaymentId, inward.AccountNumber, inward.Amount)
                    : (credit.Instruction!.PaymentId, credit.Instruction.AccountNumber, credit.Instruction.Amount!);
                return new RefusedCredit(
                    IsReturn: credit.Inward is null, parentId, account, amount, credit.row.RefusalReason!, credit.row.Since, credit.row.WindowNumber!.Value);
            })]);
    }
}
