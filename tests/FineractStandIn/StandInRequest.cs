namespace MyBank.FineractStandIn;

/// <summary>A request the stand-in was sent (CH9 R33): its method, its path below the base address, its query and its headers.</summary>
public sealed record StandInRequest(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers)
{
    /// <summary>The path and the query, as they were sent.</summary>
    public string PathAndQuery => Path + Query;

    /// <summary>The value of one parameter of the query, or null when it was not given.</summary>
    public string? Parameter(string name) =>
        Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(Query).TryGetValue(name, out var value) ? value.ToString() : null;

    public override string ToString() => $"{Method} {PathAndQuery}";
}
