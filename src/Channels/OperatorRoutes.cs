using Microsoft.Extensions.DependencyInjection;
using MyBank.Channels.Customers;
using MyBank.Channels.Feeds;
using MyBank.Platform.Operator;

namespace MyBank.Channels;

/// <summary>
/// The operator routes of Channels (CH2 R61 and R62, CH3 R12, ADR 0007 point 43): one public table, which bank-api hands to the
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

        // CH3 R12: makes a corporate customer, and gives it an account. Each names a state, as above.
        new(
            "POST",
            "/operator/channels/corporate-customers",
            [new("corporateCustomerId", required: true, OperatorFieldType.String)],
            MakeCorporateCustomer),
        new(
            "POST",
            "/operator/channels/corporate-customers/{corporateCustomerId}/accounts",
            [new("accountNumber", required: true, OperatorFieldType.String)],
            GiveAccount),
    ];

    private const string AccountNumberForm = "The field 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.";
    private const string CorporateCustomerIdForm = "is no corporate customer id: it is 1 to 35 characters, each a small letter, a digit or a hyphen.";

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
            StartFeedOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid(AccountNumberForm),
            StartFeedOutcome.NotACurrency => new OperatorAnswer.Invalid("The field 'currency' is no code of a currency that the bank knows."),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> MakeCorporateCustomer(OperatorRequest request, CancellationToken cancellationToken)
    {
        var making = request.Services.GetRequiredService<CorporateCustomerMaking>();
        var outcome = await making.Make(request.Fields["corporateCustomerId"].GetString()!, request.OperatorName, cancellationToken);
        return outcome switch
        {
            MakeCorporateCustomerOutcome.Made => new OperatorAnswer.Result(new { outcome = "made" }),
            MakeCorporateCustomerOutcome.AlreadyThere => new OperatorAnswer.Result(new { outcome = "alreadyThere" }),
            MakeCorporateCustomerOutcome.NotACorporateCustomerId => new OperatorAnswer.Invalid($"The field 'corporateCustomerId' {CorporateCustomerIdForm}"),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> GiveAccount(OperatorRequest request, CancellationToken cancellationToken)
    {
        var giving = request.Services.GetRequiredService<AccountGiving>();
        var outcome = await giving.Give(
            request.Values["corporateCustomerId"],
            request.Fields["accountNumber"].GetString()!,
            request.OperatorName,
            cancellationToken);
        return outcome switch
        {
            GiveAccountOutcome.Given => new OperatorAnswer.Result(new { outcome = "given" }),
            GiveAccountOutcome.AlreadyGiven => new OperatorAnswer.Result(new { outcome = "alreadyGiven" }),
            GiveAccountOutcome.GivenToAnother => new OperatorAnswer.Result(new { outcome = "givenToAnother" }),
            GiveAccountOutcome.NoFeed => new OperatorAnswer.Result(new { outcome = "noFeed" }),
            GiveAccountOutcome.UnknownCorporateCustomer => new OperatorAnswer.Result(new { outcome = "unknownCorporateCustomer" }),
            GiveAccountOutcome.NotACorporateCustomerId => new OperatorAnswer.Invalid($"The value 'corporateCustomerId' of the path {CorporateCustomerIdForm}"),
            GiveAccountOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid(AccountNumberForm),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }
}
