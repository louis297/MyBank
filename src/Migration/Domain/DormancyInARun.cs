using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG8 R26: whether the new core has to make an account dormant by the last date of a run. It is worked out from the package, from the plans and from the dormancy
/// period of the product, by the rule of PE5 R6, and the core is not asked what it did.
/// </summary>
internal static class DormancyInARun
{
    /// <summary>Whether the close of some date of the run has to make the account dormant. Nothing that a run does makes one open again.</summary>
    /// <param name="unusedSince">The day since which it was unused, as the package brings it.</param>
    /// <param name="uses">The business dates of the run on which a customer used it, in any order.</param>
    /// <param name="periodInDays">The dormancy period of its product, or null when that sets none.</param>
    /// <param name="dates">The dates of the run: the new core closes each of them, and none before.</param>
    public static bool Comes(BusinessDate unusedSince, IEnumerable<BusinessDate> uses, int? periodInDays, DatesOfARun dates)
    {
        if (periodInDays is not { } days)
        {
            return false;
        }

        // Up to each use, and then up to the end of the run: the last date that is closed before it is the one on which the account has gone unused for longest.
        var since = unusedSince;
        foreach (var next in uses.Order().Append(dates.Last.AddDays(1)))
        {
            if (next > dates.First && since.AddDays(days) < next)
            {
                return true;
            }

            since = next;
        }

        return false;
    }
}
