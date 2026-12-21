using Microsoft.AspNetCore.Http;

namespace MyBank.Channels.Frame;

/// <summary>
/// A contract path (CH1, Rules): one whose first segment is the letter v followed by one or more digits, compared
/// without regard to letter case.
/// </summary>
internal static class ContractPath
{
    public static bool Is(PathString path)
    {
        var value = path.Value ?? string.Empty;
        var segment = value.TrimStart('/');
        var end = segment.IndexOf('/', StringComparison.Ordinal);
        if (end >= 0)
        {
            segment = segment[..end];
        }

        return segment.Length >= 2 && (segment[0] is 'v' or 'V') && segment[1..].All(char.IsAsciiDigit);
    }
}
