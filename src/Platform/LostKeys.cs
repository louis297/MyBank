using Microsoft.Data.SqlClient;

namespace MyBank.Platform;

/// <summary>
/// A unique key that refused what a use case wrote: another request wrote first, and has committed. Written once for a use case with
/// one context (CH5 R8) and for one in a module transaction (CL3 R1).
/// </summary>
internal static class LostKeys
{
    private const int UniqueConstraintBroken = 2627;
    private const int UniqueIndexBroken = 2601;

    /// <summary>Whether SQL Server refused a row for a unique constraint or a unique index.</summary>
    public static bool Is(Exception? error)
    {
        for (var at = error; at is not null; at = at.InnerException)
        {
            if (at is SqlException { Number: UniqueConstraintBroken or UniqueIndexBroken })
            {
                return true;
            }
        }

        return false;
    }
}
