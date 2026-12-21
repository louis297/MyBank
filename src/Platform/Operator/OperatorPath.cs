using Microsoft.AspNetCore.Http;

namespace MyBank.Platform.Operator;

/// <summary>An operator path: one whose first segment is <c>operator</c>, in any letter case (CH2, "Words used below").</summary>
public static class OperatorPath
{
    public const string Segment = "operator";

    public static bool Is(PathString path)
    {
        var value = path.Value ?? string.Empty;
        if (!value.StartsWith('/'))
        {
            return false;
        }

        var end = value.IndexOf('/', 1);
        var first = end < 0 ? value[1..] : value[1..end];
        return first.Equals(Segment, StringComparison.OrdinalIgnoreCase);
    }
}
