using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What asking for a settlement window gave (CH5 R11).</summary>
public abstract record RequestWindowOutcome
{
    private RequestWindowOutcome()
    {
    }

    /// <summary>The window is recorded, by this request or by the same one before it.</summary>
    public sealed record Recorded(int WindowNumber) : RequestWindowOutcome;

    /// <summary>The store did not grant its locks. The same request may be sent again.</summary>
    public sealed record TryAgainLater : RequestWindowOutcome;
}

/// <summary>
/// The use case by which an operator asks for a settlement window (CH5 R11). It records the window, and nothing else:
/// clearing carries it out, in bank-worker.
/// </summary>
public sealed class WindowRequesting(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<WindowRequesting> logger)
{
    public async Task<RequestWindowOutcome> Request(RequestId requestId, string operatorName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestId);
        var outcome = await contexts.RecordOnce(
            async (context, token) =>
            {
                if (await context.Windows.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == requestId.Text, token) is { } there)
                {
                    return (there.WindowNumber, IsNew: false);
                }

                var window = new SettlementWindowRecord
                {
                    RequestId = requestId.Text,
                    RequestedBy = operatorName,
                    RequestedAt = time.GetUtcNow(),
                    State = StoreWords.Requested,
                };
                context.Windows.Add(window);
                await context.SaveChangesAsync(token);
                return (window.WindowNumber, IsNew: true);
            },
            cancellationToken);
        if (outcome is not UseCaseOutcome<(int WindowNumber, bool IsNew)>.Done { Value: var (number, isNew) })
        {
            logger.LogWarning("The settlement window of the request {RequestId} could not be recorded now: the store did not grant its locks three times.", requestId.Text);
            return new RequestWindowOutcome.TryAgainLater();
        }

        if (isNew)
        {
            logger.LogInformation("Recorded the settlement window {WindowNumber}, asked for by {Operator}.", number, operatorName);
        }

        return new RequestWindowOutcome.Recorded(number);
    }
}
