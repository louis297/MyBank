using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>The forms of names that the rules ask for.</summary>
public static partial class Words
{
    /// <summary>A word in lowerCamelCase: a small letter, then letters and digits.</summary>
    public static bool IsLowerCamelCase(string? text) => text is not null && LowerCamelCase().IsMatch(text);

    /// <summary>A literal segment of a path: lower case, with hyphens between words.</summary>
    public static bool IsPathSegment(string text) => PathSegment().IsMatch(text);

    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    private static partial Regex LowerCamelCase();

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex PathSegment();
}
