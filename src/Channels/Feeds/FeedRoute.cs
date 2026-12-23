using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Frame;

namespace MyBank.Channels.Feeds;

/// <summary>
/// The feed route (CH3 R2 and R16): GET /v1/accounts/{accountNumber}/entries, the operation listEntries. It looks at the
/// form of the request before anything is read, and leaves the rest to the use case.
/// </summary>
public static partial class FeedRoute
{
    /// <summary>The most entries a page holds, and the limit of a request that gives none.</summary>
    public const int MaxLimit = 100;

    public static ContractRoute ListEntries { get; } = new("GET", "/v1/accounts/{accountNumber}/entries", ["cursor", "limit"], Answer);

    private static async Task<ContractAnswer> Answer(ContractRequest request, CancellationToken cancellationToken)
    {
        if (!AccountNumber.TryOf(request.Values["accountNumber"], out var account))
        {
            return Invalid("The path parameter 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.");
        }

        var cursor = request.Query.GetValueOrDefault("cursor");
        if (cursor is not null && !CursorForm().IsMatch(cursor))
        {
            return Invalid("The query parameter 'cursor' is no cursor: it is 1 to 200 characters, each a letter, a digit, or one of - . _ ~.");
        }

        var limit = MaxLimit;
        if (request.Query.TryGetValue("limit", out var text) && !TryLimit(text, out limit))
        {
            return Invalid("The query parameter 'limit' is a whole number from 1 to 100, in digits.");
        }

        var outcome = await request.Services.GetRequiredService<FeedReading>().Read(request.CorporateCustomerId, account, cursor, limit, cancellationToken);
        return outcome switch
        {
            ReadFeedOutcome.Page page => new ContractAnswer.Result(EntryPageBody.Of(page.Of, page.LastAgreedCheckAt)),
            ReadFeedOutcome.UnknownAccount => new ContractAnswer.Error(ErrorKind.UnknownAccount),
            ReadFeedOutcome.UnknownCursor => new ContractAnswer.Error(ErrorKind.UnknownCursor),
            ReadFeedOutcome.Stopped => new ContractAnswer.Error(ErrorKind.FeedStopped),
            _ => throw new InvalidOperationException($"The feed was answered with {outcome.GetType().Name}."),
        };
    }

    private static ContractAnswer.Error Invalid(string detail) => new(ErrorKind.InvalidRequest, detail);

    private static bool TryLimit(string text, out int limit)
    {
        limit = 0;
        return LimitForm().IsMatch(text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out limit) && limit <= MaxLimit;
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._~-]{1,200}\z")]
    private static partial Regex CursorForm();

    [GeneratedRegex(@"\A[1-9][0-9]{0,2}\z")]
    private static partial Regex LimitForm();
}
