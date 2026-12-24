using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>
/// The operator routes of postings (CL3 R25), which are part of <see cref="OperatorRoutes.Table"/>. Each POST is harmless to repeat by
/// its posting reference, which does what a request id does elsewhere: the posting is the record.
/// </summary>
internal static class PostingRoutes
{
    private const string PostingReferenceField = "postingReference";
    private const string ReversesPostingIdField = "reversesPostingId";
    private const string PostingIdField = "postingId";
    private const string NarrativeField = "narrative";
    private const string LinesField = "lines";
    private const string SideField = "side";
    private const string AmountField = "amount";

    /// <summary>How every reference that an operator makes begins, so that none is ever that of another kind of caller.</summary>
    private const string OperatorPrefix = "OP-";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R20: a GL posting, and the reversal of one.
        new(
            "POST",
            "/operator/core/postings",
            [
                new(PostingReferenceField, required: true, OperatorFieldType.String),
                new(NarrativeField, required: false, OperatorFieldType.String),
                new(LinesField, required: true, OperatorFieldType.List),
            ],
            Post),
        new(
            "POST",
            "/operator/core/reversals",
            [
                new(PostingReferenceField, required: true, OperatorFieldType.String),
                new(ReversesPostingIdField, required: true, OperatorFieldType.String),
                new(NarrativeField, required: false, OperatorFieldType.String),
            ],
            Reverse),

        // R21: reads a posting.
        new("GET", "/operator/core/postings/{postingId}", [], ReadPosting),
    ];

    private static async Task<OperatorAnswer> Post(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var reference, out var narrative) is { } problem)
        {
            return problem;
        }

        var lines = new List<PostingLine>();
        foreach (var item in request.Fields[LinesField].EnumerateArray())
        {
            if (Problem(item, place: lines.Count + 1, out var line) is { } inLine)
            {
                return new OperatorAnswer.Invalid(inLine);
            }

            lines.Add(line!);
        }

        return Answer(await request.Services.GetRequiredService<GlPostings>().Post(reference!, lines, narrative, AskedBy.Of(request.OperatorName), cancellationToken));
    }

    private static async Task<OperatorAnswer> Reverse(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var reference, out var narrative) is { } problem)
        {
            return problem;
        }

        if (!TryPostingId(RouteValues.TextOf(request, ReversesPostingIdField), out var reverses))
        {
            return NoPostingId(RouteValues.Field(ReversesPostingIdField));
        }

        return Answer(await request.Services.GetRequiredService<GlPostings>().Reverse(reference!, reverses, narrative, AskedBy.Of(request.OperatorName), cancellationToken));
    }

    private static async Task<OperatorAnswer> ReadPosting(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryPostingId(request.Values[PostingIdField], out var id))
        {
            return NoPostingId(RouteValues.InPath(PostingIdField));
        }

        return await request.Services.GetRequiredService<PostingReading>().Read(id, cancellationToken) is { } posting
            ? new OperatorAnswer.Result(PostingBody.Of(posting))
            : new OperatorAnswer.Result(new { outcome = "unknownPosting" });
    }

    /// <summary>What is wrong with the two fields that a posting and a reversal both have, or null and their values.</summary>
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

    /// <summary>What is wrong with an item of the lines, as a text that names its place, or null and the line.</summary>
    private static string? Problem(JsonElement item, int place, out PostingLine? line)
    {
        line = null;
        string Field(string name) => $"{RouteValues.Field(name)} of line {place}";
        if (item.ValueKind != JsonValueKind.Object)
        {
            return $"Line {place} of the field '{LinesField}' is an object.";
        }

        if (MembersProblem(item, Field, (RouteValues.GlAccountNumberField, JsonValueKind.String), (SideField, JsonValueKind.String), (AmountField, JsonValueKind.Object)) is { } inItem)
        {
            return inItem;
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(item.GetProperty(RouteValues.GlAccountNumberField)), out var number))
        {
            return RouteValues.NoGlAccountNumber(Field(RouteValues.GlAccountNumberField)).Detail;
        }

        if (RouteValues.ValueOf<Side>(RouteValues.TextOf(item.GetProperty(SideField)), StoreWords.Of) is not { } side)
        {
            return $"{Field(SideField)} is no side: it is {StoreWords.Of(Side.Debit)} or {StoreWords.Of(Side.Credit)}.";
        }

        var amount = item.GetProperty(AmountField);
        string InAmount(string name) => Field($"{AmountField}.{name}");
        if (MembersProblem(amount, InAmount, (AmountField, JsonValueKind.String), (RouteValues.CurrencyField, JsonValueKind.String)) is { } inAmount)
        {
            return inAmount;
        }

        if (!Currency.TryFromCode(RouteValues.TextOf(amount.GetProperty(RouteValues.CurrencyField)), out var currency))
        {
            return RouteValues.NoCurrency(InAmount(RouteValues.CurrencyField)).Detail;
        }

        return Money.TryRead(RouteValues.TextOf(amount.GetProperty(AmountField)), currency, out var money) && PostingLine.TryOf(number, side, money, null, null, out line)
            ? null
            : $"{InAmount(AmountField)} is no amount above zero in {currency.Code}, with at most {currency.DecimalPlaces} decimal places.";
    }

    /// <summary>
    /// What is wrong with an object that has these members, each of its JSON type, and no other; or null. The frame has seen that none is
    /// there twice.
    /// </summary>
    private static string? MembersProblem(JsonElement value, Func<string, string> field, params (string Name, JsonValueKind Kind)[] members)
    {
        foreach (var member in value.EnumerateObject())
        {
            var its = members.SingleOrDefault(known => member.NameEquals(known.Name));
            if (its.Name is null)
            {
                return $"{field(member.Name)} is not a field of this route.";
            }

            if (member.Value.ValueKind != its.Kind)
            {
                return $"{field(its.Name)} is {(its.Kind == JsonValueKind.String ? "a string" : "an object")}.";
            }
        }

        return members.Where(known => !value.TryGetProperty(known.Name, out _)).Select(known => $"{field(known.Name)} must be there.").FirstOrDefault();
    }

    private static OperatorAnswer.Invalid NoPostingId(string what) => new($"{what} is no posting id: it is a whole number from 1, in digits, with no zero before it.");

    private static bool TryPostingId(string? text, [NotNullWhen(true)] out PostingId? id)
    {
        id = null;
        return text is { Length: > 0 } && text[0] != '0' && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && PostingId.TryOf(number, out id);
    }

    private static OperatorAnswer Answer(GlPostingOutcome outcome) => outcome is not GlPostingOutcome.Answered { Outcome: var answer }
        ? new OperatorAnswer.TryAgainLater()
        : new OperatorAnswer.Result(answer switch
        {
            PostingOutcome.Posted posted => Made("posted", posted.PostingId, posted.BookingDate, posted.ValueDate),
            PostingOutcome.AlreadyPosted already => Made("alreadyPosted", already.PostingId, already.BookingDate, already.ValueDate),
            PostingOutcome.Refused refused => RefusalBody.Of(refused.Reason),
            PostingOutcome.NamesAnAccount => new { outcome = "namesAnAccount" },
            _ => throw new InvalidOperationException($"A GL posting gave {answer}."),
        });

    private static object Made(string outcome, PostingId id, BusinessDate bookingDate, BusinessDate valueDate) =>
        new { outcome, postingId = id.ToString(), bookingDate = bookingDate.ToString(), valueDate = valueDate.ToString() };

    /// <summary>A refusal on the wire: its reason, with what was found and no field that says nothing.</summary>
    private sealed record RefusalBody(string Outcome, string Reason)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<string>? Currencies { get; init; }

        /// <summary>The place of a line.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Line { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? GlAccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Currency { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PostingId { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ReversedByPostingId { get; init; }

        public static RefusalBody Of(RefusalReason reason)
        {
            var body = new RefusalBody("refused", reason.Word);
            return reason switch
            {
                RefusalReason.Unbalanced its => body with { Currencies = [.. its.Currencies.Select(currency => currency.Code)] },
                RefusalReason.UnknownGlAccount its => body with { Line = its.Place, GlAccountNumber = its.GlAccount.Value },
                RefusalReason.WrongCurrency its => body with { Line = its.Place, Currency = its.Currency.Code },
                RefusalReason.UnexpectedAccount its => body with { Line = its.Place },
                RefusalReason.MissingAccount its => body with { Line = its.Place },
                RefusalReason.ReferenceUsed its => body with { PostingId = its.PostingId.ToString() },
                RefusalReason.AlreadyReversed its => body with { ReversedByPostingId = its.ReversedBy.ToString() },
                _ => body,
            };
        }
    }

    /// <summary>A posting on the wire.</summary>
    private sealed record PostingBody(
        string Outcome,
        string PostingId,
        string PostingReference,
        string PostingKind,
        string BookingDate,
        string ValueDate,
        string RecordedDateTime,
        string AskedBy,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Narrative,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReversesPostingId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReversedByPostingId,
        IReadOnlyList<LineBody> Lines)
    {
        public static PostingBody Of(Posting posting) => new(
            "found",
            posting.Id.ToString(),
            posting.Reference.Value,
            StoreWords.Of(posting.Kind),
            posting.BookingDate.ToString(),
            posting.ValueDate.ToString(),
            InstantText.Of(posting.RecordedAt),
            posting.AskedBy,
            posting.Narrative?.Value,
            posting.Reverses?.ToString(),
            posting.ReversedBy?.ToString(),
            [.. posting.Lines.Select(LineBody.Of)]);
    }

    /// <summary>A posting line on the wire. The account and the line number are there when it names an account.</summary>
    private sealed record LineBody(
        string GlAccountNumber,
        string Side,
        AmountBody Amount,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccountId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LineNumber)
    {
        public static LineBody Of(PostingLine line) =>
            new(line.GlAccount.Value, StoreWords.Of(line.Side), AmountBody.Of(line.Amount), line.Account?.ToString(), line.LineNumber?.Value);
    }
}
