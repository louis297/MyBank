using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Payments;

/// <summary>
/// The operator routes of Payments (CH5 R24 and R25, CH6 R30, ADR 0007 point 43): one public table, which bank-api hands to the
/// operator frame beside that of Channels. Payments maps none of them itself. Each POST has a request id, and is harmless to
/// repeat by it.
/// </summary>
public static class OperatorRoutes
{
    private const string PaymentIdField = "paymentId";
    private const string ReturnReasonField = "returnReason";
    private const string InwardPaymentIdField = "inwardPaymentId";
    private const string WindowNumberValue = "windowNumber";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R10: injects an inward payment.
        new(
            "POST",
            "/operator/payments/inward-payments",
            [
                new(InwardPaymentForm.RequestIdField, required: true, OperatorFieldType.String),
                new(InwardPaymentForm.AccountNumberField, required: true, OperatorFieldType.String),
                new(InwardPaymentForm.AmountField, required: true, OperatorFieldType.Object),
                new(InwardPaymentForm.PayerField, required: true, OperatorFieldType.Object),
                new(InwardPaymentForm.ReferenceField, required: false, OperatorFieldType.String),
            ],
            InjectInwardPayment),

        // R12: says that an outward payment comes back.
        new(
            "POST",
            "/operator/payments/returned-outward-payments",
            [
                new(InwardPaymentForm.RequestIdField, required: true, OperatorFieldType.String),
                new(PaymentIdField, required: true, OperatorFieldType.String),
                new(ReturnReasonField, required: true, OperatorFieldType.String),
            ],
            RecordReturn),

        // CH6 R30: recalls an inward payment. It is the one route of these whose use case asks a backend.
        new(
            "POST",
            "/operator/payments/recalls",
            [
                new(InwardPaymentForm.RequestIdField, required: true, OperatorFieldType.String),
                new(InwardPaymentIdField, required: true, OperatorFieldType.String),
            ],
            Recall),

        // R11 and R21: asks for a settlement window, and reads one.
        new("POST", "/operator/payments/settlement-windows", [new(InwardPaymentForm.RequestIdField, required: true, OperatorFieldType.String)], RequestWindow),
        new("GET", "/operator/payments/settlement-windows/{windowNumber}", [], ReadWindow),
    ];

    private static async Task<OperatorAnswer> InjectInwardPayment(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (InwardPaymentForm.Problem(request.Fields, out var requestId, out var payment) is { } problem)
        {
            return new OperatorAnswer.Invalid(problem);
        }

        var outcome = await request.Services.GetRequiredService<InwardPaymentInjecting>().Inject(requestId!, payment!, request.OperatorName, cancellationToken);
        return outcome switch
        {
            InjectOutcome.Recorded recorded => new OperatorAnswer.Result(new { outcome = "recorded", inwardPaymentId = recorded.InwardPaymentId }),
            InjectOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> RecordReturn(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(TextOf(request, InwardPaymentForm.RequestIdField), out var requestId))
        {
            return new OperatorAnswer.Invalid(InwardPaymentForm.NoRequestId);
        }

        var paymentId = TextOf(request, PaymentIdField);
        if (paymentId is null || !ContractText.IsId(paymentId))
        {
            return NoId(PaymentIdField, "payment id");
        }

        if (!ReturnReason.TryOf(TextOf(request, ReturnReasonField), out var reason))
        {
            return new OperatorAnswer.Invalid($"The field '{ReturnReasonField}' is no return reason that the bank gives: it is one of {string.Join(", ", ReturnReason.Codes)}.");
        }

        var outcome = await request.Services.GetRequiredService<ReturnRecording>().Record(requestId, paymentId, reason, request.OperatorName, cancellationToken);
        return outcome switch
        {
            ReturnOutcome.Recorded => new OperatorAnswer.Result(new { outcome = "recorded" }),
            ReturnOutcome.UnknownPayment => new OperatorAnswer.Result(new { outcome = "unknownPayment" }),
            ReturnOutcome.NotAnOutwardPayment => new OperatorAnswer.Result(new { outcome = "notAnOutwardPayment" }),
            ReturnOutcome.AlreadyReturned => new OperatorAnswer.Result(new { outcome = "alreadyReturned" }),
            ReturnOutcome.NotSent notSent => new OperatorAnswer.Result(new { outcome = "notSent", state = notSent.State }),
            ReturnOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> Recall(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(TextOf(request, InwardPaymentForm.RequestIdField), out var requestId))
        {
            return new OperatorAnswer.Invalid(InwardPaymentForm.NoRequestId);
        }

        var inwardPaymentId = TextOf(request, InwardPaymentIdField);
        if (inwardPaymentId is null || !ContractText.IsId(inwardPaymentId))
        {
            return NoId(InwardPaymentIdField, "inward payment id");
        }

        var outcome = await request.Services.GetRequiredService<Recalling>().Recall(requestId, inwardPaymentId, request.OperatorName, cancellationToken);
        return outcome switch
        {
            RecallOutcome.Recalled => new OperatorAnswer.Result(new { outcome = "recalled" }),
            RecallOutcome.NotCovered => new OperatorAnswer.Result(new { outcome = "notCovered" }),
            RecallOutcome.UnknownInwardPayment => new OperatorAnswer.Result(new { outcome = "unknownInwardPayment" }),
            RecallOutcome.AlreadyRecalled recalled => new OperatorAnswer.Result(new { outcome = "alreadyRecalled", state = recalled.State }),
            RecallOutcome.NotArrived notArrived => new OperatorAnswer.Result(new { outcome = "notArrived", state = notArrived.State }),
            RecallOutcome.AlreadyReturned => new OperatorAnswer.Result(new { outcome = "alreadyReturned" }),
            RecallOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> RequestWindow(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(TextOf(request, InwardPaymentForm.RequestIdField), out var requestId))
        {
            return new OperatorAnswer.Invalid(InwardPaymentForm.NoRequestId);
        }

        return await request.Services.GetRequiredService<WindowRequesting>().Request(requestId, request.OperatorName, cancellationToken) switch
        {
            RequestWindowOutcome.Recorded recorded => new OperatorAnswer.Result(new { outcome = "recorded", windowNumber = recorded.WindowNumber }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadWindow(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!int.TryParse(request.Values[WindowNumberValue], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1)
        {
            return new OperatorAnswer.Invalid($"The value '{WindowNumberValue}' of the path is no window number: it is a whole number from 1 to {int.MaxValue}, in digits.");
        }

        return await request.Services.GetRequiredService<WindowReading>().Read(number, cancellationToken) is { } window
            ? new OperatorAnswer.Result(WindowBody.Of(window))
            : new OperatorAnswer.Result(new { outcome = "unknownWindow" });
    }

    private static OperatorAnswer.Invalid NoId(string field, string what) =>
        new($"The field '{field}' is no {what}: it is 1 to 35 characters, each a letter, a digit or a hyphen.");

    private static string? TextOf(OperatorRequest request, string field) => InwardPaymentForm.TextOf(request.Fields[field]);

    /// <summary>A settlement window on the wire (R25). A time that the window does not have yet is left out.</summary>
    private sealed record WindowBody(
        string Outcome,
        int WindowNumber,
        string State,
        string RequestedBy,
        string RequestedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CutOffDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SettledDateTime,
        int PaymentsSent,
        int Bookings,
        int BookingsNotBooked)
    {
        public static WindowBody Of(WindowReport window) => new(
            "found",
            window.WindowNumber,
            window.State,
            window.RequestedBy,
            Instant(window.RequestedAt),
            window.CutOffAt is { } cutOff ? Instant(cutOff) : null,
            window.SettledAt is { } settled ? Instant(settled) : null,
            window.PaymentsSent,
            window.Bookings,
            window.BookingsNotBooked);

        /// <summary>An instant in UTC in whole seconds, as ADR 0006 point 54 writes one. The part of a second is cut off.</summary>
        private static string Instant(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
