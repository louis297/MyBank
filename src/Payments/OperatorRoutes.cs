using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Payments;

/// <summary>
/// The operator routes of Payments (CH5 R24 and R25, CH6 R30, CH10 R40, CO2 R27, ADR 0007 point 43): one public table, which bank-api hands to the
/// operator frame beside that of Channels. Payments maps none of them itself. Each POST has a request id, and is harmless to
/// repeat by it.
/// </summary>
public static class OperatorRoutes
{
    private const string PaymentIdField = "paymentId";
    private const string ReturnReasonField = "returnReason";
    private const string InwardPaymentIdField = "inwardPaymentId";
    private const string WindowNumberValue = "windowNumber";
    private const string FormOfAnId = "it is 1 to 35 characters, each a letter, a digit or a hyphen.";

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

        // CH10 R40: reads what waits for the backend, what the backend refused, and one inward payment.
        new("GET", "/operator/payments/waiting-work", [], ReadWaitingWork),
        new("GET", "/operator/payments/refused-credits", [], ReadRefusedCredits),
        new("GET", "/operator/payments/inward-payments/{inwardPaymentId}", [], ReadInwardPayment),

        // CO2 R27: the figures by which a store that was backed up and restored is shown to have arrived as it left.
        new("GET", "/operator/payments/store-figures", [], ReadStoreFigures),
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
            RecallOutcome.Refused refused => new OperatorAnswer.Result(new { outcome = "refused", reason = refused.Reason }),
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

    private static async Task<OperatorAnswer> ReadStoreFigures(OperatorRequest request, CancellationToken cancellationToken)
    {
        var figures = await request.Services.GetRequiredService<StoreFiguresReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new { schema = figures.Schema, tables = figures.Tables.Select(table => new { name = table.Name, rows = table.Rows, digest = table.Digest }) });
    }

    private static async Task<OperatorAnswer> ReadWaitingWork(OperatorRequest request, CancellationToken cancellationToken)
    {
        var work = await request.Services.GetRequiredService<WaitingWorkReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new
        {
            instructions = work.Instructions,
            recalls = work.Recalls,
            clearingBookings = work.ClearingBookings,
            waiting = work.Longest.Select(WaitingBody.From),
        });
    }

    private static async Task<OperatorAnswer> ReadRefusedCredits(OperatorRequest request, CancellationToken cancellationToken)
    {
        var credits = await request.Services.GetRequiredService<RefusedCreditReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new
        {
            inwardPayments = credits.InwardPayments,
            returns = credits.Returns,
            heldForCustomers = credits.HeldForCustomers.Select(AmountBody.Of),
            refused = credits.Last.Select(RefusedBody.From),
        });
    }

    private static async Task<OperatorAnswer> ReadInwardPayment(OperatorRequest request, CancellationToken cancellationToken)
    {
        var inwardPaymentId = request.Values[InwardPaymentIdField];
        if (inwardPaymentId is null || !ContractText.IsId(inwardPaymentId))
        {
            return new OperatorAnswer.Invalid($"The value '{InwardPaymentIdField}' of the path is no inward payment id: {FormOfAnId}");
        }

        return await request.Services.GetRequiredService<InwardPaymentReading>().Read(inwardPaymentId, cancellationToken) is { } payment
            ? new OperatorAnswer.Result(InwardPaymentBody.Of(payment))
            : new OperatorAnswer.Result(new { outcome = "unknownInwardPayment" });
    }

    private static OperatorAnswer.Invalid NoId(string field, string what) => new($"The field '{field}' is no {what}: {FormOfAnId}");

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
        int BookingsNotBooked,
        int BookingsRefused)
    {
        public static WindowBody Of(WindowReport window) => new(
            "found",
            window.WindowNumber,
            window.State,
            window.RequestedBy,
            InstantText.Of(window.RequestedAt),
            window.CutOffAt is { } cutOff ? InstantText.Of(cutOff) : null,
            window.SettledAt is { } settled ? InstantText.Of(settled) : null,
            window.PaymentsSent,
            window.Bookings,
            window.BookingsNotBooked,
            window.BookingsRefused);
    }

    /// <summary>An amount on the wire, in the decimals of its currency.</summary>
    private sealed record AmountBody(string Amount, string Currency)
    {
        public static AmountBody Of(Money money) => new(money.ToString(), money.Currency.Code);
    }

    /// <summary>What a credit of clearing is the credit of, on the wire.</summary>
    private static string CreditOf(bool isReturn) => isReturn ? "return" : "inwardPayment";

    /// <summary>What the backend last said, on the wire.</summary>
    private sealed record AskedBody(int Times, string LastDateTime, string LastReason);

    /// <summary>One piece of waiting work on the wire (CH10 R40). A field that its kind does not have is left out.</summary>
    private sealed record WaitingBody(
        string Kind,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Of,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PaymentId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InwardPaymentId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CorporateCustomerId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InstructionId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ReturnInstruction,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? WindowNumber,
        string AccountNumber,
        AmountBody Amount,
        string SinceDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AskedBody? Asked)
    {
        public static WaitingBody From(WaitingItem item)
        {
            var asked = item.Asked is { } said ? new AskedBody(said.Times, InstantText.Of(said.LastAt), said.LastReason) : null;
            var body = new WaitingBody(
                string.Empty, null, null, null, null, null, null, null, item.AccountNumber, AmountBody.Of(item.Amount), InstantText.Of(item.Since), asked);
            return item switch
            {
                WaitingItem.Instruction of => body with
                {
                    Kind = "instruction",
                    PaymentId = of.PaymentId,
                    CorporateCustomerId = of.CorporateCustomerId,
                    InstructionId = of.InstructionId,
                    ReturnInstruction = of.IsReturn,
                },
                WaitingItem.Recall of => body with { Kind = "recall", InwardPaymentId = of.InwardPaymentId },
                WaitingItem.ClearingBooking of => body with
                {
                    Kind = "clearingBooking",
                    Of = CreditOf(of.IsReturn),
                    PaymentId = of.IsReturn ? of.ParentId : null,
                    InwardPaymentId = of.IsReturn ? null : of.ParentId,
                    WindowNumber = of.WindowNumber,
                },
                _ => throw new InvalidOperationException($"The waiting work {item.GetType().Name} has no form on the wire."),
            };
        }
    }

    /// <summary>A refused credit on the wire (CH10 R40).</summary>
    private sealed record RefusedBody(
        string Of,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PaymentId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InwardPaymentId,
        string AccountNumber,
        AmountBody Amount,
        string Reason,
        string RefusedDateTime,
        int WindowNumber)
    {
        public static RefusedBody From(RefusedCredit credit) => new(
            CreditOf(credit.IsReturn),
            credit.IsReturn ? credit.ParentId : null,
            credit.IsReturn ? null : credit.ParentId,
            credit.AccountNumber,
            AmountBody.Of(credit.Amount),
            credit.Reason,
            InstantText.Of(credit.RefusedAt),
            credit.WindowNumber);
    }

    /// <summary>The credit of an inward payment on the wire (CH10 R40).</summary>
    private sealed record CreditBody(
        string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? WindowNumber,
        string SinceDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason);

    /// <summary>A return debit on the wire (CH10 R40): of a return instruction, or of a recall.</summary>
    private sealed record ReturnDebitBody(
        string By,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PaymentId,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequestedBy,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequestedDateTime,
        string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
        string SinceDateTime);

    /// <summary>One inward payment on the wire (CH10 R40).</summary>
    private sealed record InwardPaymentBody(
        string Outcome,
        string InwardPaymentId,
        string AccountNumber,
        AmountBody Amount,
        string InjectedBy,
        string InjectedDateTime,
        CreditBody Credit,
        IEnumerable<ReturnDebitBody> ReturnDebits)
    {
        public static InwardPaymentBody Of(InwardPaymentReport payment) => new(
            "found",
            payment.InwardPaymentId,
            payment.AccountNumber,
            AmountBody.Of(payment.Amount),
            payment.InjectedBy,
            InstantText.Of(payment.InjectedAt),
            new CreditBody(payment.Credit.State, payment.Credit.WindowNumber, InstantText.Of(payment.Credit.Since), payment.Credit.Reason),
            payment.ReturnDebits.Select(debit => new ReturnDebitBody(
                debit.PaymentId is null ? "recall" : "returnInstruction",
                debit.PaymentId,
                debit.RecalledBy,
                debit.RecalledAt is { } at ? InstantText.Of(at) : null,
                debit.State,
                debit.Reason,
                InstantText.Of(debit.Since))));
    }
}
