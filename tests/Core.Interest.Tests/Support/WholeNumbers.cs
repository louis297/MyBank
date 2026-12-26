namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// The arithmetic of the tests that hold interest to a calculation which shares nothing with the code of the bank: in whole numbers, with money in cents and
/// interest in hundred-millionths of a dollar.
/// </summary>
internal static class WholeNumbers
{
    /// <summary>What half a cent is in hundred-millionths of a dollar. What has accrued is paid when it comes to that.</summary>
    public const long HalfACent = 500_000;

    /// <summary>The interest of one day, rounded half away from zero. A balance below zero earns nothing.</summary>
    /// <param name="tiers">The rates: from how many cents each holds, and thousandths of a percent.</param>
    /// <param name="cents">The balance.</param>
    /// <param name="days">As how many days the date counts.</param>
    /// <param name="ofAYear">How many of them a year has.</param>
    public static long OfADay((long From, long Rate)[] tiers, long cents, long days, long ofAYear)
    {
        // Cents times thousandths of a percent are ten-millionths of a dollar, and so ten times as many hundred-millionths.
        var interest = 0L;
        for (var at = 0; at < tiers.Length; at++)
        {
            var upTo = at + 1 < tiers.Length ? Math.Min(cents, tiers[at + 1].From) : cents;
            interest += Math.Max(0, upTo - tiers[at].From) * tiers[at].Rate * 10;
        }

        return ((2 * interest * days) + ofAYear) / (2 * ofAYear);
    }

    /// <summary>What accrued interest above zero rounds to, in cents.</summary>
    public static long Cents(long accrued) => (accrued + HalfACent) / (2 * HalfACent);

    /// <summary>The tax of an interest payment, in cents, rounded half away from zero.</summary>
    /// <param name="cents">The interest payment.</param>
    /// <param name="rate">The tax rate, in hundredths of a percent.</param>
    public static long TaxOf(long cents, long rate) => ((2 * cents * rate) + 10_000) / 20_000;

    /// <summary>Interest as the bank writes it, with eight decimal places.</summary>
    public static string Text(long interest) => $"{(interest < 0 ? "-" : string.Empty)}{Math.Abs(interest) / 100_000_000}.{Math.Abs(interest) % 100_000_000:D8}";
}
