using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Waiting;

/// <summary>
/// Keeps what a backend last said of a booking that it gave no answer for (CH10 R16): one row for each booking, written anew
/// each time. Nothing decides by it, so a row that cannot be written changes nothing for whoever asked.
/// </summary>
internal static class LastSaid
{
    /// <summary>How many code points of the port's text are kept.</summary>
    public const int Kept = 400;

    /// <summary>Writes, in a transaction of its own, that the port answered "try again later" for a booking, with its text.</summary>
    public static async Task KeepLastSaid(
        this ModuleContexts<PaymentsDbContext> contexts, BookingReference reference, string said, TimeProvider time, ILogger logger, CancellationToken cancellationToken)
    {
        var text = Cut(said);
        try
        {
            var outcome = await contexts.Run(
                async (context, token) =>
                {
                    var now = time.GetUtcNow();
                    var changed = await context.BookingWaits
                        .Where(row => row.BookingReference == reference.Text)
                        .ExecuteUpdateAsync(
                            set => set.SetProperty(row => row.Times, row => row.Times + 1).SetProperty(row => row.LastAt, now).SetProperty(row => row.LastReason, text), token);
                    if (changed == 0)
                    {
                        context.BookingWaits.Add(new BookingWaitRecord { BookingReference = reference.Text, Times = 1, LastAt = now, LastReason = text });
                        await context.SaveChangesAsync(token);
                    }

                    return true;
                },
                cancellationToken);
            if (outcome is not UseCaseOutcome<bool>.Done)
            {
                logger.LogWarning("What the backend last said of the booking {BookingReference} is not kept: the store did not grant its locks three times.", reference.Text);
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(error, "What the backend last said of the booking {BookingReference} is not kept.", reference.Text);
        }
    }

    /// <summary>The first code points of a text. A pair of surrogates is one, and is never cut in two.</summary>
    private static string Cut(string text)
    {
        var end = 0;
        for (var points = 0; points < Kept && end < text.Length; points++)
        {
            end += end + 1 < text.Length && char.IsSurrogatePair(text[end], text[end + 1]) ? 2 : 1;
        }

        return text[..end];
    }
}
