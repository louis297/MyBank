using Microsoft.Data.SqlClient;

namespace MyBank.Platform;

/// <summary>
/// The running again of a use case that lost a lock (ADR 0002 point 42, CH2 R9), written once for a use case with one context
/// and for one in a module transaction (CL1 R3).
/// </summary>
internal static class LostLocks
{
    /// <summary>How many times a use case is run at most.</summary>
    public const int Runs = 3;

    private const int Deadlock = 1205;
    private const int LockNotGranted = 1222;

    /// <summary>Runs the use case from its start, at most three times in all. Any failure but a lost lock reaches the caller as it is.</summary>
    /// <param name="run">One run: it makes its own transaction, commits it when it ends well, and leaves nothing of it otherwise.</param>
    public static async Task<UseCaseOutcome<T>> RunAgain<T>(Func<Task<T>> run)
    {
        for (var number = 1; number <= Runs; number++)
        {
            try
            {
                return new UseCaseOutcome<T>.Done(await run());
            }
            catch (Exception error) when (Is(error))
            {
            }
        }

        return new UseCaseOutcome<T>.TryAgainLater();
    }

    /// <summary>
    /// Whether a use case is run again after the failure: SQL Server's errors above, and an application lock that was not granted
    /// (CL1 R4).
    /// </summary>
    public static bool Is(Exception error)
    {
        for (var at = error; at is not null; at = at.InnerException)
        {
            if (at is SqlException { Number: Deadlock or LockNotGranted } or LockNotGrantedException)
            {
                return true;
            }
        }

        return false;
    }
}
