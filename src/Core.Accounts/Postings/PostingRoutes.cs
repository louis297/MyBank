using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;
using LedgerWords = MyBank.Core.Ledger.Store.StoreWords;

namespace MyBank.Core.Accounts.Postings;

/// <summary>
/// The operator routes of account postings (CL7 R21), which are part of <see cref="OperatorRoutes.Table"/>. Each POST is harmless to repeat
/// by its posting reference, which does what a request id does elsewhere: the posting is the record.
/// </summary>
internal static class PostingRoutes
{
    private const string PostingReferenceField = "postingReference";
    private const string ReversesPostingIdField = "reversesPostingId";
    private const string NarrativeField = "narrative";
    private const string FromAccountNumberField = "fromAccountNumber";
    private const string ToAccountNumberField = "toAccountNumber";
    private const string AfterLineNumberField = "afterLineNumber";

    /// <summary>How every reference that an operator makes begins, so that none is ever that of another kind of caller.</summary>
    private const string OperatorPrefix = "OP-";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R13: money for an account, money from one, and money from one account to another.
        new("POST", "/operator/core/credits", OfAnAccount, (request, cancellationToken) => Post(request, postings => postings.Credit, cancellationToken)),
        new("POST", "/operator/core/debits", OfAnAccount, (request, cancellationToken) => Post(request, postings => postings.Debit, cancellationToken)),
        new(
            "POST",
            "/operator/core/transfers",
            [
                new(PostingReferenceField, required: true, OperatorFieldType.String),
                new(FromAccountNumberField, required: true, OperatorFieldType.String),
                new(ToAccountNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.AmountField, required: true, OperatorFieldType.Object),
                new(RouteValues.ValueDateField, required: false, OperatorFieldType.String),
                new(NarrativeField, required: false, OperatorFieldType.String),
            ],
            Transfer),

        // R16: reverses a posting, whether or not it names an account.
        new(
            "POST",
            "/operator/core/reversals",
            [
                new(PostingReferenceField, required: true, OperatorFieldType.String),
                new(ReversesPostingIdField, required: true, OperatorFieldType.String),
                new(NarrativeField, required: false, OperatorFieldType.String),
            ],
            Reverse),

        // R19: reads the lines of an account, with its balance.
        new("GET", "/operator/core/accounts/{accountNumber}/lines/{afterLineNumber}", [], ReadLines),
    ];

    /// <summary>The fields of a credit, which are those of a debit.</summary>
    private static IReadOnlyList<OperatorField> OfAnAccount =>
    [
        new(PostingReferenceField, required: true, OperatorFieldType.String),
        new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
        new(RouteValues.AmountField, required: true, OperatorFieldType.Object),
        new(RouteValues.GlAccountNumberField, required: true, OperatorFieldType.String),
        new(RouteValues.ValueDateField, required: false, OperatorFieldType.String),
        new(NarrativeField, required: false, OperatorFieldType.String),
    ];

    /// <summary>A credit or a debit, as the use case is asked for it.</summary>
    private delegate Task<AccountPostingOutcome> PostToAnAccount(
        PostingReference reference,
        AccountNumber account,
        Money amount,
        GlAccountNumber otherSide,
        BusinessDate? valueDate,
        Narrative? narrative,
        AskedBy askedBy,
        CancellationToken cancellationToken);

    private static async Task<OperatorAnswer> Post(OperatorRequest request, Func<AccountPostings, PostToAnAccount> useCase, CancellationToken cancellationToken)
    {
        if (Problem(request, out var reference, out var narrative) is { } problem)
        {
            return problem;
        }

        if (RouteValues.AccountProblem(request, RouteValues.AccountNumberField, out var account) is { } ofTheAccount)
        {
            return ofTheAccount;
        }

        if (RouteValues.AmountProblem(request, out var amount) is { } ofTheAmount)
        {
            return ofTheAmount;
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.GlAccountNumberField), out var otherSide))
        {
            return RouteValues.NoGlAccountNumber();
        }

        if (RouteValues.ValueDateProblem(request, out var valueDate) is { } ofTheValueDate)
        {
            return ofTheValueDate;
        }

        var post = useCase(request.Services.GetRequiredService<AccountPostings>());
        return Answer(await post(reference!, account!, amount!, otherSide, valueDate, narrative, AskedBy.Of(request.OperatorName), cancellationToken));
    }

    private static async Task<OperatorAnswer> Transfer(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var reference, out var narrative) is { } problem)
        {
            return problem;
        }

        if (RouteValues.AccountProblem(request, FromAccountNumberField, out var from) is { } ofTheFirst)
        {
            return ofTheFirst;
        }

        if (RouteValues.AccountProblem(request, ToAccountNumberField, out var to) is { } ofTheSecond)
        {
            return ofTheSecond;
        }

        if (RouteValues.AmountProblem(request, out var amount) is { } ofTheAmount)
        {
            return ofTheAmount;
        }

        if (RouteValues.ValueDateProblem(request, out var valueDate) is { } ofTheValueDate)
        {
            return ofTheValueDate;
        }

        return Answer(await request.Services.GetRequiredService<AccountPostings>().Transfer(
            reference!, from!, to!, amount!, valueDate, narrative, AskedBy.Of(request.OperatorName), cancellationToken));
    }

    private static async Task<OperatorAnswer> Reverse(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var reference, out var narrative) is { } problem)
        {
            return problem;
        }

        if (!TryPostingId(RouteValues.TextOf(request, ReversesPostingIdField), out var reverses))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.Field(ReversesPostingIdField)} is no posting id: it is a whole number from 1, in digits, with no zero before it.");
        }

        return Answer(await request.Services.GetRequiredService<PostingReversing>().Reverse(reference!, reverses, narrative, AskedBy.Of(request.OperatorName), cancellationToken));
    }

    private static async Task<OperatorAnswer> ReadLines(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (request.Services.GetRequiredService<IAccountNumberRule>().Read(request.Values[RouteValues.AccountNumberField]) is not { } number)
        {
            return RouteValues.NoAccountNumber(RouteValues.InPath(RouteValues.AccountNumberField));
        }

        if (!AccountsText.TryDigits(request.Values[AfterLineNumberField], out var after))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.InPath(AfterLineNumberField)} is no line number: it is a whole number from 0, in digits, with no zero before it.");
        }

        return await request.Services.GetRequiredService<AccountLinesReading>().Read(number, after, cancellationToken) is { } account
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = account.Number.Value,
                currency = account.Currency.Code,
                balance = AmountBody.Of(account.Balance.Kept),
                availableBalance = AmountBody.Of(account.Balance.Available),
                lastLineNumber = account.Balance.LastLineNumber,
                lines = account.Lines.Select(LineBody.Of),
            })
            : new OperatorAnswer.Result(new { outcome = "unknownAccount" });
    }

    /// <summary>What is wrong with the two fields that every request to post has, or null and their values.</summary>
    private static OperatorAnswer.Invalid? Problem(OperatorRequest request, out PostingReference? reference, out Narrative? narrative)
    {
        narrative = null;
        var text = RouteValues.TextOf(request, PostingReferenceField);
        if (!PostingReference.TryOf(text, out reference) || !text!.StartsWith(OperatorPrefix, StringComparison.Ordinal) || text.Length == OperatorPrefix.Length)
        {
            return new($"{RouteValues.Field(PostingReferenceField)} is no posting reference of an operator: it is {OperatorPrefix} and then 1 to 32 letters, digits and hyphens.");
        }

        return request.Fields.ContainsKey(NarrativeField) && !Narrative.TryOf(RouteValues.TextOf(request, NarrativeField), out narrative)
            ? new($"{RouteValues.Field(NarrativeField)} is no text of 1 to {Narrative.Longest} characters on one line.")
            : null;
    }

    private static bool TryPostingId(string? text, [NotNullWhen(true)] out PostingId? id)
    {
        id = null;
        return AccountsText.TryDigits(text, out var number) && PostingId.TryOf(number, out id);
    }

    private static OperatorAnswer Answer(AccountPostingOutcome outcome) => outcome switch
    {
        AccountPostingOutcome.Posted posted => Made("posted", posted.PostingId, posted.BookingDate, posted.ValueDate),
        AccountPostingOutcome.AlreadyPosted already => Made("alreadyPosted", already.PostingId, already.BookingDate, already.ValueDate),
        AccountPostingOutcome.Refused refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
        AccountPostingOutcome.RefusedByTheLedger refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
        _ => new OperatorAnswer.TryAgainLater(),
    };

    private static OperatorAnswer.Result Made(string outcome, PostingId id, BusinessDate bookingDate, BusinessDate valueDate) =>
        new(new { outcome, postingId = id.ToString(), bookingDate = bookingDate.ToString(), valueDate = valueDate.ToString() });

    /// <summary>A refusal on the wire: which kind its reason is of, the reason, and what was found, with no field that says nothing.</summary>
    private sealed record RefusalBody(string Outcome, string ReasonKind, string Reason)
    {
        /// <summary>The kind of a posting that is not reversed.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PostingKind { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountFreezeId { get; init; }

        /// <summary>What the account freeze blocks.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Blocks { get; init; }

        /// <summary>The place of a line.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Line { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? GlAccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Currency { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? OpenedDate { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? UnusedSinceDate { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? AvailableBalance { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BusinessDate { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PostingId { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReversedByPostingId { get; init; }

        /// <summary>A reason of the bank's business.</summary>
        public static RefusalBody Of(AccountPostingRefusal reason)
        {
            var body = new RefusalBody("refused", "business", reason.Word);
            return reason switch
            {
                AccountPostingRefusal.UnknownAccount its => body with { AccountNumber = its.Account.Value },
                AccountPostingRefusal.WrongCurrency its => body with { AccountNumber = its.Account.Value, Currency = its.Currency.Code },
                AccountPostingRefusal.ValueDateBeforeOpening its => body with { AccountNumber = its.Account.Value, OpenedDate = its.OpenedOn.ToString() },
                AccountPostingRefusal.NotAMovement its => body with { PostingKind = LedgerWords.Of(its.Kind) },
                AccountPostingRefusal.AccountClosed its => body with { AccountNumber = its.Account.Value },
                AccountPostingRefusal.AccountFrozen its => body with { AccountNumber = its.Account.Value, AccountFreezeId = its.Freeze.ToString(), Blocks = its.Blocks.Word() },
                AccountPostingRefusal.AccountDormant its => body with { AccountNumber = its.Account.Value },
                AccountPostingRefusal.InsufficientFunds its => body with { AvailableBalance = AmountBody.Of(its.Available) },
                AccountPostingRefusal.UnusedSinceLaterDate its => body with { AccountNumber = its.Account.Value, UnusedSinceDate = its.UnusedSince.ToString() },
                _ => body,
            };
        }

        /// <summary>A reason of bookkeeping, with the fields that it has at the routes of the ledger.</summary>
        public static RefusalBody Of(RefusalReason reason)
        {
            var body = new RefusalBody("refused", "bookkeeping", reason.Word);
            return reason switch
            {
                RefusalReason.ValueDateAfterBusinessDate its => body with { BusinessDate = its.BusinessDate.ToString() },
                RefusalReason.UnknownGlAccount its => body with { Line = its.Place, GlAccountNumber = its.GlAccount.Value },
                RefusalReason.WrongCurrency its => body with { Line = its.Place, Currency = its.Currency.Code },
                RefusalReason.MissingAccount its => body with { Line = its.Place },
                RefusalReason.ReferenceUsed its => body with { PostingId = its.PostingId.ToString() },
                RefusalReason.AlreadyReversed its => body with { ReversedByPostingId = its.ReversedBy.ToString() },
                _ => body,
            };
        }
    }

    /// <summary>A line of an account on the wire.</summary>
    private sealed record LineBody(
        long LineNumber,
        string Side,
        AmountBody Amount,
        string PostingId,
        string PostingReference,
        string PostingKind,
        string BookingDate,
        string ValueDate,
        string RecordedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Narrative,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReversesPostingId)
    {
        public static LineBody Of(AccountLine line) => new(
            line.LineNumber.Value,
            LedgerWords.Of(line.Side),
            AmountBody.Of(line.Amount),
            line.PostingId.ToString(),
            line.Reference.Value,
            LedgerWords.Of(line.Kind),
            line.BookingDate.ToString(),
            line.ValueDate.ToString(),
            InstantText.Of(line.RecordedAt),
            line.Narrative?.Value,
            line.Reverses?.ToString());
    }
}
