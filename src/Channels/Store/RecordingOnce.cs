using Microsoft.EntityFrameworkCore;
using MyBank.Platform;

namespace MyBank.Channels.Store;

/// <summary>How a request of an operator is recorded once, however often it comes and by however many at once (CH5 R8).</summary>
internal static class RecordingOnce
{
    /// <summary>
    /// How many times a request begins again at most after another won a key. It loses one only to a request that has
    /// committed, so one request seldom loses more than twice.
    /// </summary>
    private const int Attempts = 5;

    /// <summary>
    /// Runs a use case that reads the record it would write, and then writes it. When a unique key refuses what it wrote,
    /// another request wrote first, and has committed: the use case begins again, from its first read, and finds that record.
    /// </summary>
    public static async Task<UseCaseOutcome<T>> RecordOnce<T>(
        this ModuleContexts<ChannelsDbContext> contexts, Func<ChannelsDbContext, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                return await contexts.Run(useCase, cancellationToken);
            }
            catch (DbUpdateException error) when (ModuleContexts<ChannelsDbContext>.LostAKey(error))
            {
            }
        }

        return new UseCaseOutcome<T>.TryAgainLater();
    }
}
