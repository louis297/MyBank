namespace MyBank.Channels.Feeds;

/// <summary>The feed route (CH3 R2 and R16): GET /v1/accounts/{accountNumber}/entries, the operation listEntries.</summary>
public static class FeedRoute
{
    /// <summary>The most entries a page holds, and the limit of a request that gives none.</summary>
    public const int MaxLimit = 100;

    public static ContractRoute ListEntries { get; } =
        new("GET", "/v1/accounts/{accountNumber}/entries", ["cursor", "limit"], (_, _) => throw new NotImplementedException());
}
