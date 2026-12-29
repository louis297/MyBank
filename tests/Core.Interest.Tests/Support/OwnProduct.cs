using MyBank.Core.Products.Domain;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A product as a test keeps it, to work out interest by a calculation that shares nothing with the code of the bank.</summary>
/// <param name="code">Its product code.</param>
/// <param name="tiers">The rates that it was opened with: from how many cents each holds, and thousandths of a percent.</param>
/// <param name="dormancyDays">Its dormancy period in days, when it sets one.</param>
/// <param name="hasTheDayCountOfTheTests">Whether it counts its days by <see cref="DayCountOfTheTests"/>, and not as 1 of 365 each.</param>
internal sealed class OwnProduct(ProductCode code, (long From, long Rate)[] tiers, int? dormancyDays = null, bool hasTheDayCountOfTheTests = false)
{
    private readonly List<(int HoldsFrom, (long From, long Rate)[] Tiers)> _rateSets = [(int.MinValue, tiers)];

    public ProductCode Code => code;

    public int? DormancyDays => dormancyDays;

    /// <summary>Other rates hold from a day on, until those of a later day do.</summary>
    public void ChangesRates(int holdsFrom, (long From, long Rate)[] tiers) => _rateSets.Add((holdsFrom, tiers));

    /// <summary>What a balance in cents earns on a day.</summary>
    public long InterestOf(int day, long balance)
    {
        var holds = _rateSets[0];
        foreach (var rateSet in _rateSets)
        {
            // Of two from one day, the one that was set last.
            if (rateSet.HoldsFrom <= day && rateSet.HoldsFrom >= holds.HoldsFrom)
            {
                holds = rateSet;
            }
        }

        var (days, ofAYear) = hasTheDayCountOfTheTests ? (InterestFixture.Day(day).ToDateOnly().Day switch { 1 => 2, 2 => 0, _ => 1 }, 360) : (1, 365);
        return OfADay(holds.Tiers, balance, days, ofAYear);
    }
}
