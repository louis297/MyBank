using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What injecting an inward payment gave (CH5 R10).</summary>
public abstract record InjectOutcome
{
    private InjectOutcome()
    {
    }

    /// <summary>The inward payment is recorded, by this request or by the same one before it.</summary>
    public sealed record Recorded(string InwardPaymentId) : InjectOutcome;

    /// <summary>The request id was used with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : InjectOutcome;

    /// <summary>The store did not grant its locks. The same request may be sent again.</summary>
    public sealed record TryAgainLater : InjectOutcome;
}

/// <summary>
/// The use case by which an operator injects an inward payment (CH5 R8 and R10). It records the payment, the booking of its
/// credit, and that the booking waits for a settlement window. It asks no backend.
/// </summary>
public sealed class InwardPaymentInjecting(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<InwardPaymentInjecting> logger)
{
    public async Task<InjectOutcome> Inject(RequestId requestId, InwardPayment payment, string operatorName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestId);
        ArgumentNullException.ThrowIfNull(payment);
        var outcome = await contexts.RecordOnce(
            async (context, token) => await context.InwardPayments.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == requestId.Text, token) is { } there
                ? (Record: there, IsNew: false)
                : (Record: await Write(context, requestId, payment, operatorName, token), IsNew: true),
            cancellationToken);
        if (outcome is not UseCaseOutcome<(InwardPaymentRecord Record, bool IsNew)>.Done { Value: var (record, isNew) })
        {
            logger.LogWarning("The inward payment of the request {RequestId} could not be recorded now: the store did not grant its locks three times.", requestId.Text);
            return new InjectOutcome.TryAgainLater();
        }

        if (record.Content() != payment)
        {
            logger.LogWarning(
                "{Operator} sent the request id {RequestId} again with another inward payment. The inward payment {InwardPaymentId} is as it was.",
                operatorName, requestId.Text, record.InwardPaymentId);
            return new InjectOutcome.RequestIdReused();
        }

        if (isNew)
        {
            logger.LogInformation(
                "Recorded the inward payment {InwardPaymentId}, on {Account}, of {Amount}, injected by {Operator}.",
                record.InwardPaymentId, record.AccountNumber, record.Amount.ToLogText(), operatorName);
        }

        return new InjectOutcome.Recorded(record.InwardPaymentId);
    }

    /// <summary>Writes the three rows of a first request: the payment, its credit, and that the credit waits.</summary>
    private async Task<InwardPaymentRecord> Write(
        PaymentsDbContext context, RequestId requestId, InwardPayment payment, string operatorName, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var record = new InwardPaymentRecord
        {
            InwardPaymentId = PaymentIds.NewInwardPaymentId(),
            RequestId = requestId.Text,
            AccountNumber = payment.Account.Text,
            Currency = payment.Amount.Currency,
            Amount = payment.Amount,
            PayerName = payment.Payer.Name,
            PayerAccount = payment.Payer.Account,
            Reference = payment.Reference,
            InjectedBy = operatorName,
            InjectedAt = now,
        };
        context.InwardPayments.Add(record);
        context.AddWaitingCredit(new BookingRecord
        {
            BookingReference = PaymentIds.NewBookingReference().Text,
            InwardPaymentId = record.InwardPaymentId,
            Direction = StoreWords.Of(Direction.Credit),
            RecordedAt = now,
        });
        await context.SaveChangesAsync(cancellationToken);
        return record;
    }
}
