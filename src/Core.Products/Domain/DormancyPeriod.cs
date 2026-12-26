using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// The dormancy period of a product (PE5 R4): the number of business dates after which an account under it that no customer has used becomes dormant.
/// Every calendar day is a business date, so it is a number of days.
/// </summary>
public sealed record DormancyPeriod
{
    /// <summary>The shortest period.</summary>
    public const int Fewest = 1;

    /// <summary>The longest period.</summary>
    public const int Most = 9999;

    private DormancyPeriod(int days) => Days = days;

    public int Days { get; }

    /// <summary>The period of so many days: 1 to 9,999. False when it is none.</summary>
    public static bool TryOf(long days, [NotNullWhen(true)] out DormancyPeriod? period)
    {
        period = days is >= Fewest and <= Most ? new DormancyPeriod((int)days) : null;
        return period is not null;
    }

    /// <summary>The period of so many days. Throws when it is none.</summary>
    public static DormancyPeriod Of(int days) =>
        TryOf(days, out var period) ? period : throw new ArgumentOutOfRangeException(nameof(days), days, $"A dormancy period is {Fewest} to {Most} days.");

    /// <summary>The number of days, in digits.</summary>
    public override string ToString() => Days.ToString(CultureInfo.InvariantCulture);
}
