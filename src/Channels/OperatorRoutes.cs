using Microsoft.Extensions.DependencyInjection;
using MyBank.Channels.Feeds;
using MyBank.Platform.Operator;

namespace MyBank.Channels;

/// <summary>
/// The operator routes of Channels (CH2 R61 and R62, ADR 0007 point 43): one public table, which bank-api hands to the
/// operator frame. Channels maps none of them itself.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R62: starts a feed. The request names a state, so a repeat is harmless by what it asks for.
        new(
            "POST",
            "/operator/channels/feeds",
            [new("accountNumber", required: true, OperatorFieldType.String), new("currency", required: true, OperatorFieldType.String)],
            StartFeed),
    ];

    private static async Task<OperatorAnswer> StartFeed(OperatorRequest request, CancellationToken cancellationToken)
    {
        var starting = request.Services.GetRequiredService<FeedStarting>();
        var outcome = await starting.Start(
            request.Fields["accountNumber"].GetString()!,
            request.Fields["currency"].GetString()!,
            request.OperatorName,
            cancellationToken);
        return outcome switch
        {
            StartFeedOutcome.Started => new OperatorAnswer.Result(new { outcome = "started" }),
            StartFeedOutcome.AlreadyStarted => new OperatorAnswer.Result(new { outcome = "alreadyStarted" }),
            StartFeedOutcome.CurrencyDiffers => new OperatorAnswer.Result(new { outcome = "currencyDiffers" }),
            StartFeedOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid("The field 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits."),
            StartFeedOutcome.NotACurrency => new OperatorAnswer.Invalid("The field 'currency' is no code of a currency that the bank knows."),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }
}
