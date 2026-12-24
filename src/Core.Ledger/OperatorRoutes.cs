using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Ledger;

/// <summary>
/// The operator routes of the ledger (CL1 R25 and R26, ADR 0007 point 43): one public table, which bank-api hands to the operator
/// frame beside those of Channels and Payments. The ledger maps none of them itself. Neither POST has a request id: each is
/// harmless to repeat by what it asks for.
/// </summary>
public static class OperatorRoutes
{
    private const string FirstBusinessDateField = "firstBusinessDate";
    private const string CalendarModeField = "calendarMode";
    private const string BusinessDateField = "businessDate";
    private const string DateForm = "yyyy-MM-dd";
    private const string FormOfADate = "it is a date of the calendar, written YYYY-MM-DD, in digits.";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R10: sets the first business date, and the calendar mode with it.
        new(
            "POST",
            "/operator/core/first-business-date",
            [
                new(FirstBusinessDateField, required: true, OperatorFieldType.String),
                new(CalendarModeField, required: false, OperatorFieldType.String),
            ],
            SetFirstBusinessDate),

        // R14: reads the business date.
        new("GET", "/operator/core/business-date", [], ReadPicture),

        // R19 and R22: asks for the close of the business date, and reads one and what became of the request.
        new("POST", "/operator/core/closed-business-dates", [new(BusinessDateField, required: true, OperatorFieldType.String)], RequestClose),
        new("GET", "/operator/core/closed-business-dates/{businessDate}", [], ReadBusinessDate),
    ];

    private static async Task<OperatorAnswer> SetFirstBusinessDate(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryDate(TextOf(request, FirstBusinessDateField), out var date))
        {
            return NoDate($"The field '{FirstBusinessDateField}'");
        }

        CalendarMode? mode = null;
        if (request.Fields.ContainsKey(CalendarModeField))
        {
            mode = ModeOf(TextOf(request, CalendarModeField));
            if (mode is null)
            {
                return new OperatorAnswer.Invalid(
                    $"The field '{CalendarModeField}' is no calendar mode: it is one of {string.Join(", ", Enum.GetValues<CalendarMode>().Select(StoreWords.Of))}.");
            }
        }

        return await request.Services.GetRequiredService<FirstBusinessDateSetting>().Set(date, mode, request.OperatorName, cancellationToken) switch
        {
            SetFirstBusinessDateOutcome.Set set => Held("set", set.Date, set.Mode),
            SetFirstBusinessDateOutcome.AlreadySet already => Held("alreadySet", already.Date, already.Mode),
            SetFirstBusinessDateOutcome.SetOtherwise otherwise => Held("setOtherwise", otherwise.Date, otherwise.Mode),
            SetFirstBusinessDateOutcome.LaterThanCalendar later =>
                new OperatorAnswer.Result(new { outcome = "laterThanCalendar", calendarDate = later.CalendarDate.ToString(DateForm, CultureInfo.InvariantCulture) }),
            _ => new OperatorAnswer.TryAgainLater(),
        };

        static OperatorAnswer Held(string outcome, BusinessDate date, CalendarMode mode) =>
            new OperatorAnswer.Result(new { outcome, firstBusinessDate = date.ToString(), calendarMode = StoreWords.Of(mode) });
    }

    private static async Task<OperatorAnswer> ReadPicture(OperatorRequest request, CancellationToken cancellationToken) =>
        new OperatorAnswer.Result(PictureBody.Of(await request.Services.GetRequiredService<BusinessDateReading>().Picture(cancellationToken)));

    private static async Task<OperatorAnswer> RequestClose(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryDate(TextOf(request, BusinessDateField), out var date))
        {
            return NoDate($"The field '{BusinessDateField}'");
        }

        return await request.Services.GetRequiredService<CloseRequesting>().Request(date, request.OperatorName, cancellationToken) switch
        {
            RequestCloseOutcome.Recorded => new OperatorAnswer.Result(new { outcome = "recorded" }),
            RequestCloseOutcome.AlreadyRequested => new OperatorAnswer.Result(new { outcome = "alreadyRequested" }),
            RequestCloseOutcome.AlreadyClosed => new OperatorAnswer.Result(new { outcome = "alreadyClosed" }),
            RequestCloseOutcome.NotTheBusinessDate not => new OperatorAnswer.Result(new { outcome = "notTheBusinessDate", businessDate = not.BusinessDate.ToString() }),
            RequestCloseOutcome.NoBusinessDate => new OperatorAnswer.Result(new { outcome = "noBusinessDate" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadBusinessDate(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryDate(request.Values[BusinessDateField], out var date))
        {
            return NoDate($"The value '{BusinessDateField}' of the path");
        }

        return await request.Services.GetRequiredService<BusinessDateReading>().Read(date, cancellationToken) is { } report
            ? new OperatorAnswer.Result(ReportBody.Of(report))
            : new OperatorAnswer.Result(new { outcome = "unknownBusinessDate" });
    }

    private static OperatorAnswer.Invalid NoDate(string what) => new($"{what} is no business date: {FormOfADate}");

    private static bool TryDate(string? text, out BusinessDate date)
    {
        var isDate = DateOnly.TryParseExact(text, DateForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out var calendarDate);
        date = BusinessDate.FromDateOnly(calendarDate);
        return isDate;
    }

    private static CalendarMode? ModeOf(string? text) =>
        Enum.GetValues<CalendarMode>().Cast<CalendarMode?>().SingleOrDefault(mode => string.Equals(StoreWords.Of(mode!.Value), text, StringComparison.Ordinal));

    /// <summary>The text of a field, or null when it holds half a character.</summary>
    private static string? TextOf(OperatorRequest request, string field)
    {
        try
        {
            return request.Fields[field].GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The picture on the wire. A field that says nothing is left out.</summary>
    private sealed record PictureBody(
        string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BusinessDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CalendarMode,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FirstBusinessDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SetBy,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SetDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OpenedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosingSinceDateTime,
        bool TakingBusiness,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NotTakingBusinessReason,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Due,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DueDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DaysBehind)
    {
        public static PictureBody Of(BusinessDatePicture picture) => picture.Current is not { } current
            ? new("none", null, null, null, null, null, null, null, picture.IsTakingBusiness, null, null, null, null)
            : new(
                StoreWords.Of(current.State),
                current.Date.ToString(),
                StoreWords.Of(current.First.Mode),
                current.First.Date.ToString(),
                current.First.SetBy,
                InstantText.Of(current.First.SetAt),
                InstantText.Of(current.OpenedAt),
                TextOf(current.ClosingSince),
                picture.IsTakingBusiness,
                picture.NotTakingBusiness switch
                {
                    null => null,
                    Domain.NotTakingBusinessReason.Closing => "closing",
                    Domain.NotTakingBusinessReason.Due => "due",
                    var other => throw new InvalidOperationException($"The core has a business date, and takes no business for the reason {other}."),
                },
                current.Calendar?.IsDue,
                TextOf(current.Calendar?.DueAt),
                current.Calendar?.DaysBehind);
    }

    /// <summary>One business date on the wire. A time that it does not have yet is left out.</summary>
    private sealed record ReportBody(
        string Outcome,
        string BusinessDate,
        string State,
        string OpenedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosingSinceDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CloseRequestBody? CloseRequest)
    {
        public static ReportBody Of(BusinessDateReport report) => new(
            "found",
            report.Date.ToString(),
            StoreWords.Of(report.State),
            InstantText.Of(report.OpenedAt),
            TextOf(report.ClosingSince),
            TextOf(report.ClosedAt),
            report.CloseRequest is { } request ? CloseRequestBody.Of(request) : null);
    }

    /// <summary>A close request on the wire. The reason is there when it is refused, and the end when it has ended.</summary>
    private sealed record CloseRequestBody(
        string State,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
        string RequestedBy,
        string RequestedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EndedDateTime)
    {
        public static CloseRequestBody Of(CloseRequestReport request) => new(
            StoreWords.Of(request.State),
            request.Reason is { } reason ? StoreWords.Of(reason) : null,
            request.RequestedBy,
            InstantText.Of(request.RequestedAt),
            TextOf(request.EndedAt));
    }

    private static string? TextOf(DateTimeOffset? at) => at is { } instant ? InstantText.Of(instant) : null;
}
