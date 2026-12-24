using System.Globalization;
using System.Text.Json;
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

    private static Task<OperatorAnswer> SetFirstBusinessDate(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ReadPicture(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> RequestClose(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ReadBusinessDate(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
