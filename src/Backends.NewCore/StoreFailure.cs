using System.Data.Common;

namespace MyBank.Backends.NewCore;

/// <summary>
/// What it is that the core's store failed (MG1, "Rules"): a call of the core's public interface ended with an exception of the database, or with one that
/// such an exception is the cause of.
/// </summary>
internal static class StoreFailure
{
    /// <summary>
    /// Makes the call, and gives what is to be answered when the store failed. A call that its caller has cancelled ends as a cancellation, whatever the
    /// database made of it.
    /// </summary>
    /// <param name="call">The call of the core.</param>
    /// <param name="failed">Makes the answer from the reason: which exception it was, and none of its text (R19, R25).</param>
    /// <param name="cancellationToken">The cancellation of the caller.</param>
    public static async Task<T> Answered<T>(Func<Task<T>> call, Func<string, T> failed, CancellationToken cancellationToken)
    {
        try
        {
            return await call();
        }
        catch (Exception error) when (In(error) is { } failure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return failed($"The store of the new core failed: {failure.GetType().Name}");
        }
    }

    /// <summary>The exception of the database, or null when there is none.</summary>
    private static Exception? In(Exception error)
    {
        for (var at = error; at is not null; at = at.InnerException)
        {
            if (at is DbException or TimeoutException)
            {
                return at;
            }
        }

        return null;
    }
}
