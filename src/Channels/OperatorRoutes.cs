using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Channels.Credentials;
using MyBank.Channels.Customers;
using MyBank.Channels.Feeds;
using MyBank.Channels.Intake;
using MyBank.Platform;
using MyBank.Platform.Operator;

namespace MyBank.Channels;

/// <summary>
/// The operator routes of Channels (CH2 R61 and R62, CH3 R12, CH7 R20, CH10 R39, ADR 0007 point 43): one public table, which bank-api hands to the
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

        // CH7 R20: issues a credential, reads those of a corporate customer, and withdraws one. The answer of the first is
        // the one response of the bank that holds a secret.
        new(
            "POST",
            "/operator/channels/corporate-customers/{corporateCustomerId}/credentials",
            [new("requestId", required: true, OperatorFieldType.String)],
            IssueCredential),
        new("GET", "/operator/channels/corporate-customers/{corporateCustomerId}/credentials", [], ReadCredentials),
        new(
            "POST",
            "/operator/channels/withdrawn-credentials",
            [new("credentialId", required: true, OperatorFieldType.String)],
            WithdrawCredential),

        // CH10 R39: ends a corporate customer's use of an account, and withdraws an account's feed.
        new(
            "POST",
            "/operator/channels/corporate-customers/{corporateCustomerId}/withdrawn-accounts",
            [
                new("requestId", required: true, OperatorFieldType.String),
                new("accountNumber", required: true, OperatorFieldType.String),
                new("reason", required: true, OperatorFieldType.String),
            ],
            WithdrawAccount),
        new(
            "POST",
            "/operator/channels/withdrawn-feeds",
            [
                new("requestId", required: true, OperatorFieldType.String),
                new("accountNumber", required: true, OperatorFieldType.String),
                new("reason", required: true, OperatorFieldType.String),
            ],
            WithdrawFeed),

        // CH10 R39: confirms the business date that the bank is held at. The request names a state, as above.
        new(
            "POST",
            "/operator/channels/confirmed-business-dates",
            [new("businessDate", required: true, OperatorFieldType.String)],
            ConfirmBusinessDate),

        // CH10 R39: the two reads.
        new("GET", "/operator/channels/feeds", [], ReadFeeds),
        new("GET", "/operator/channels/corporate-customers", [], ReadCorporateCustomers),
    ];

    private const string AccountNumberForm = "The field 'accountNumber' is no account number: it is written BB-bbbb-AAAAAAA-SSS, in digits.";
    private const string RequestIdForm = "The field 'requestId' is no request id: it is 1 to 35 characters, each a letter, a digit or a hyphen.";
    private const string ReasonForm = "The field 'reason' is no reason: it is one line of 1 to 140 characters.";
    private const string CorporateCustomerIdForm = "is no corporate customer id: it is 1 to 35 characters, each a small letter, a digit or a hyphen.";

    private const string CorporateCustomerIdInPath = $"The value 'corporateCustomerId' of the path {CorporateCustomerIdForm}";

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
            GiveAccountOutcome.NotACorporateCustomerId => new OperatorAnswer.Invalid(CorporateCustomerIdInPath),
            GiveAccountOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid(AccountNumberForm),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> IssueCredential(OperatorRequest request, CancellationToken cancellationToken)
    {
        var issuing = request.Services.GetRequiredService<CredentialIssuing>();
        var outcome = await issuing.Issue(request.Values["corporateCustomerId"], request.Fields["requestId"].GetString()!, request.OperatorName, cancellationToken);
        return outcome switch
        {
            IssueOutcome.Issued issued => new OperatorAnswer.Result(new { outcome = "issued", credentialId = issued.Secret.Id.Text, secret = issued.Secret.Text }),
            IssueOutcome.AlreadyIssued already => new OperatorAnswer.Result(new { outcome = "alreadyIssued", credentialId = already.Id.Text }),
            IssueOutcome.UnknownCorporateCustomer => new OperatorAnswer.Result(new { outcome = "unknownCorporateCustomer" }),
            IssueOutcome.TwoLive => new OperatorAnswer.Result(new { outcome = "twoLive" }),
            IssueOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            IssueOutcome.NotACorporateCustomerId => new OperatorAnswer.Invalid(CorporateCustomerIdInPath),
            IssueOutcome.NotARequestId => new OperatorAnswer.Invalid(RequestIdForm),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadCredentials(OperatorRequest request, CancellationToken cancellationToken)
    {
        var reading = request.Services.GetRequiredService<CredentialReading>();
        return await reading.Read(request.Values["corporateCustomerId"], cancellationToken) switch
        {
            ReadCredentialsOutcome.Found found => new OperatorAnswer.Result(new { outcome = "found", credentials = found.Credentials.Select(CredentialBody.Of) }),
            ReadCredentialsOutcome.UnknownCorporateCustomer => new OperatorAnswer.Result(new { outcome = "unknownCorporateCustomer" }),
            _ => new OperatorAnswer.Invalid(CorporateCustomerIdInPath),
        };
    }

    private static async Task<OperatorAnswer> WithdrawCredential(OperatorRequest request, CancellationToken cancellationToken)
    {
        var withdrawing = request.Services.GetRequiredService<CredentialWithdrawing>();
        return await withdrawing.Withdraw(request.Fields["credentialId"].GetString()!, request.OperatorName, cancellationToken) switch
        {
            WithdrawOutcome.Withdrawn => new OperatorAnswer.Result(new { outcome = "withdrawn" }),
            WithdrawOutcome.AlreadyWithdrawn => new OperatorAnswer.Result(new { outcome = "alreadyWithdrawn" }),
            WithdrawOutcome.UnknownCredential => new OperatorAnswer.Result(new { outcome = "unknownCredential" }),
            WithdrawOutcome.NotACredentialId => new OperatorAnswer.Invalid("The field 'credentialId' is no credential id: it is 32 hexadecimal digits in lower case."),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> WithdrawAccount(OperatorRequest request, CancellationToken cancellationToken)
    {
        var withdrawing = request.Services.GetRequiredService<AccountWithdrawing>();
        var outcome = await withdrawing.Withdraw(
            request.Fields["requestId"].GetString()!,
            request.Values["corporateCustomerId"],
            request.Fields["accountNumber"].GetString()!,
            request.Fields["reason"].GetString()!,
            request.OperatorName,
            cancellationToken);
        return outcome switch
        {
            WithdrawAccountOutcome.Withdrawn => new OperatorAnswer.Result(new { outcome = "withdrawn" }),
            WithdrawAccountOutcome.NotGiven => new OperatorAnswer.Result(new { outcome = "notGiven" }),
            WithdrawAccountOutcome.UnknownCorporateCustomer => new OperatorAnswer.Result(new { outcome = "unknownCorporateCustomer" }),
            WithdrawAccountOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            WithdrawAccountOutcome.NotARequestId => new OperatorAnswer.Invalid(RequestIdForm),
            WithdrawAccountOutcome.NotACorporateCustomerId => new OperatorAnswer.Invalid(CorporateCustomerIdInPath),
            WithdrawAccountOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid(AccountNumberForm),
            WithdrawAccountOutcome.NotAReason => new OperatorAnswer.Invalid(ReasonForm),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> WithdrawFeed(OperatorRequest request, CancellationToken cancellationToken)
    {
        var withdrawing = request.Services.GetRequiredService<FeedWithdrawing>();
        var outcome = await withdrawing.Withdraw(
            request.Fields["requestId"].GetString()!,
            request.Fields["accountNumber"].GetString()!,
            request.Fields["reason"].GetString()!,
            request.OperatorName,
            cancellationToken);
        return outcome switch
        {
            WithdrawFeedOutcome.Withdrawn => new OperatorAnswer.Result(new { outcome = "withdrawn" }),
            WithdrawFeedOutcome.NoFeed => new OperatorAnswer.Result(new { outcome = "noFeed" }),
            WithdrawFeedOutcome.HasAgreed => new OperatorAnswer.Result(new { outcome = "hasAgreed" }),
            WithdrawFeedOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            WithdrawFeedOutcome.NotARequestId => new OperatorAnswer.Invalid(RequestIdForm),
            WithdrawFeedOutcome.NotAnAccountNumber => new OperatorAnswer.Invalid(AccountNumberForm),
            WithdrawFeedOutcome.NotAReason => new OperatorAnswer.Invalid(ReasonForm),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ConfirmBusinessDate(OperatorRequest request, CancellationToken cancellationToken)
    {
        var confirming = request.Services.GetRequiredService<BusinessDateConfirming>();
        return await confirming.Confirm(request.Fields["businessDate"].GetString()!, request.OperatorName, cancellationToken) switch
        {
            ConfirmBusinessDateOutcome.Confirmed => new OperatorAnswer.Result(new { outcome = "confirmed" }),
            ConfirmBusinessDateOutcome.AlreadyAccepted => new OperatorAnswer.Result(new { outcome = "alreadyAccepted" }),
            ConfirmBusinessDateOutcome.NotHeld { HeldAt: { } held } => new OperatorAnswer.Result(new { outcome = "notHeld", heldBusinessDate = held.ToString() }),
            ConfirmBusinessDateOutcome.NotHeld => new OperatorAnswer.Result(new { outcome = "notHeld" }),
            ConfirmBusinessDateOutcome.NotADate => new OperatorAnswer.Invalid("The field 'businessDate' is no business date: it is a date of the calendar, written YYYY-MM-DD, in digits."),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadFeeds(OperatorRequest request, CancellationToken cancellationToken) =>
        new OperatorAnswer.Result(FeedsBody.Of(await request.Services.GetRequiredService<FeedsReading>().Read(cancellationToken)));

    private static async Task<OperatorAnswer> ReadCorporateCustomers(OperatorRequest request, CancellationToken cancellationToken)
    {
        var customers = await request.Services.GetRequiredService<CorporateCustomerReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new { corporateCustomers = customers.Select(CorporateCustomerBody.Of) });
    }

    /// <summary>What an operator reads of the feeds, on the wire (CH10 R39). A field that has no value is left out, as in each record below.</summary>
    private sealed record FeedsBody(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AcceptedBusinessDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HeldBusinessDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HeldSinceDateTime,
        IEnumerable<FeedBody> Feeds)
    {
        public static FeedsBody Of(FeedsReport report) => new(
            report.Accepted?.ToString(),
            report.Held?.BusinessDate.ToString(),
            report.Held is { } held ? InstantText.Of(held.Since) : null,
            report.Feeds.Select(FeedBody.Of));
    }

    /// <summary>One feed on the wire.</summary>
    private sealed record FeedBody(
        int FeedId,
        string AccountNumber,
        string Currency,
        string StartedBy,
        string StartedDateTime,
        long LastSequenceNumber,
        long ServingLimit,
        AmountBody LastStatementBalance,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CheckedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextStatementDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StoppedBody? Stopped,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? GivenTo,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Replaces,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WithdrawnBody? Withdrawn)
    {
        public static FeedBody Of(FeedReport feed) => new(
            feed.FeedId,
            feed.AccountNumber,
            feed.LastStatementBalance.Currency.Code,
            feed.StartedBy,
            InstantText.Of(feed.StartedAt),
            feed.LastSequenceNumber,
            feed.ServingLimit,
            new AmountBody(feed.LastStatementBalance.ToString(), feed.LastStatementBalance.Currency.Code),
            feed.CheckedAt is { } at ? InstantText.Of(at) : null,
            feed.NextStatementDate?.ToString(),
            feed.Stopped is { } stop
                ? new StoppedBody(InstantText.Of(stop.Since), stop.Reason, stop.ItemId is null ? null : new ItemBody(stop.ItemBackend!, stop.ItemId))
                : null,
            feed.GivenTo,
            feed.Replaces,
            feed.Withdrawn is { } end ? new WithdrawnBody(end.By, InstantText.Of(end.At), end.Reason) : null);
    }

    /// <summary>An amount on the wire, in the decimals of its currency.</summary>
    private sealed record AmountBody(string Amount, string Currency);

    /// <summary>Why a feed is stopped, on the wire, with the source reference of the item when an item was the reason.</summary>
    private sealed record StoppedBody(
        string SinceDateTime, string Reason, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemBody? Item);

    private sealed record ItemBody(string Backend, string Id);

    private sealed record WithdrawnBody(string By, string DateTime, string Reason);

    /// <summary>One corporate customer on the wire (CH10 R39), with the accounts that it may use.</summary>
    private sealed record CorporateCustomerBody(string CorporateCustomerId, string MadeBy, string MadeDateTime, IEnumerable<GivenAccountBody> Accounts)
    {
        public static CorporateCustomerBody Of(CorporateCustomerReport customer) => new(
            customer.CorporateCustomerId,
            customer.MadeBy,
            InstantText.Of(customer.MadeAt),
            customer.Accounts.Select(account => new GivenAccountBody(account.AccountNumber, account.Currency.Code, account.GivenBy, InstantText.Of(account.GivenAt))));
    }

    private sealed record GivenAccountBody(string AccountNumber, string Currency, string GivenBy, string GivenDateTime);

    /// <summary>A credential on the wire (CH7 R19). What a live credential does not have is left out.</summary>
    private sealed record CredentialBody(
        string CredentialId,
        string IssuedBy,
        string IssuedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WithdrawnBy,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WithdrawnDateTime)
    {
        public static CredentialBody Of(CredentialReport credential) => new(
            credential.CredentialId,
            credential.IssuedBy,
            InstantText.Of(credential.IssuedAt),
            credential.WithdrawnBy,
            credential.WithdrawnAt is { } withdrawn ? InstantText.Of(withdrawn) : null);
    }
}
