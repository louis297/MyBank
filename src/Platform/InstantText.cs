using System.Globalization;

namespace MyBank.Platform;

/// <summary>
/// An instant as the bank writes one (ADR 0006 point 54, CH3 R25): in UTC, as <c>yyyy-MM-ddTHH:mm:ssZ</c>, cut down to the
/// second and never rounded up.
/// </summary>
public static class InstantText
{
    public static string Of(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
