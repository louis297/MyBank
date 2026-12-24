using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform.Operator;
using MyBank.Primitives;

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

    /// <summary>How every reference that an operator makes begins, so that none is ever that of another kind of caller.</summary>
    private const string OperatorPrefix = "OP-";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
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
    ];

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
        return text is { Length: > 0 } && text[0] != '0' && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && PostingId.TryOf(number, out id);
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
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountNumber { get; init; }

        /// <summary>The place of a line.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Line { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? GlAccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Currency { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? AvailableBalance { get; init; }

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
                AccountPostingRefusal.InsufficientFunds its => body with { AvailableBalance = AmountBody.Of(its.Available) },
                _ => body,
            };
        }

        /// <summary>A reason of bookkeeping, with the fields that it has at the routes of the ledger.</summary>
        public static RefusalBody Of(RefusalReason reason)
        {
            var body = new RefusalBody("refused", "bookkeeping", reason.Word);
            return reason switch
            {
                RefusalReason.UnknownGlAccount its => body with { Line = its.Place, GlAccountNumber = its.GlAccount.Value },
                RefusalReason.WrongCurrency its => body with { Line = its.Place, Currency = its.Currency.Code },
                RefusalReason.MissingAccount its => body with { Line = its.Place },
                RefusalReason.ReferenceUsed its => body with { PostingId = its.PostingId.ToString() },
                RefusalReason.AlreadyReversed its => body with { ReversedByPostingId = its.ReversedBy.ToString() },
                _ => body,
            };
        }
    }
}
