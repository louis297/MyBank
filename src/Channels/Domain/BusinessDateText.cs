using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>A business date as a client and an operator write one: <c>yyyy-MM-dd</c>, in digits, and a date of the calendar.</summary>
public static class BusinessDateText
{
    public static bool TryRead(string text, [NotNullWhen(true)] out BusinessDate? date)
    {
        date = null;
        return text.Length == 10 && text[4] == '-' && text[7] == '-'
            && TryNumber(text[..4], out var year) && TryNumber(text[5..7], out var month) && TryNumber(text[8..], out var day)
            && BusinessDate.TryOf(year, month, day, out date);
    }

    private static bool TryNumber(string digits, out int number) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
