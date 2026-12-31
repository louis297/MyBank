using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Tax;

/// <summary>
/// The operator routes of the tax data of a customer (PE4 R25), which are part of <see cref="OperatorRoutes.Table"/>. A tax number is in a body only: no path has
/// one, and no answer about a wrong one repeats it.
/// </summary>
internal static class TaxDataRoutes
{
    private const string Path = "/operator/core/customers/{customerNumber}/tax-data";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R13: what a customer gave the bank for the tax office, from a business date on.
        new(
            "POST",
            Path,
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.HoldsFromDateField, required: true, OperatorFieldType.String),
                new(RouteValues.TaxNumberField, required: false, OperatorFieldType.String),
                new(RouteValues.ChosenRateField, required: false, OperatorFieldType.String),
                new(RouteValues.ExemptField, required: true, OperatorFieldType.TrueOrFalse),
            ],
            Set),

        // R14: every record of it, and how the customer is taxed today.
        new("GET", Path, [], Read),
    ];

    private static async Task<OperatorAnswer> Set(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CustomerInPathProblem(request, out var customer) is { } problem)
        {
            return problem;
        }

        if (!TaxDataRequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        // Were an operator to use one first, a load could not set what it is for.
        if (id.IsOfATakingOn)
        {
            return RouteValues.RequestIdOfATakingOn();
        }

        if (RouteValues.DateProblem(request, RouteValues.HoldsFromDateField, out var holdsFrom) is { } ofTheDate)
        {
            return ofTheDate;
        }

        if (TaxDataProblem(request, out var taxData) is { } ofTheTaxData)
        {
            return ofTheTaxData;
        }

        var setting = request.Services.GetRequiredService<TaxDataSetting>();
        return await setting.Set(id, new TaxDataChange(customer!, holdsFrom, taxData), AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            SetTaxDataOutcome.Set its => new OperatorAnswer.Result(new { outcome = "set", taxDataNumber = its.Number.Value }),
            SetTaxDataOutcome.AlreadySet its => new OperatorAnswer.Result(new { outcome = "alreadySet", taxDataNumber = its.Number.Value }),
            SetTaxDataOutcome.Refused { Reason: TaxDataRefusal.BeforeBusinessDate its } =>
                new OperatorAnswer.Result(new { outcome = "refused", reason = its.Word, businessDate = its.BusinessDate.ToString() }),
            SetTaxDataOutcome.Refused { Reason: TaxDataRefusal.NotAllowed its } => new OperatorAnswer.Result(new { outcome = "refused", reason = its.Word, ruleReason = its.RuleReason }),
            SetTaxDataOutcome.Refused its => new OperatorAnswer.Result(new { outcome = "refused", reason = its.Reason.Word }),
            SetTaxDataOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> Read(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CustomerInPathProblem(request, out var customer) is { } problem)
        {
            return problem;
        }

        return await request.Services.GetRequiredService<TaxDataReading>().Read(customer!, cancellationToken) is { } its
            ? new OperatorAnswer.Result(new TaxDataBody(
                "found", its.Customer.Value, its.Kind.Word(), its.TaxRule, [.. its.Records.Select(record => RecordBody.Of(record.Record, record.Span))], its.HoldsNow?.Value,
                its.Now?.Treatment.Word(), its.Now?.Rate?.ToString()))
            : new OperatorAnswer.Result(new { outcome = "unknownCustomer" });
    }

    /// <summary>What is wrong with the tax data of the body, or null and the tax data. The tax rule of the core reads the tax number.</summary>
    private static OperatorAnswer.Invalid? TaxDataProblem(OperatorRequest request, out TaxData taxData)
    {
        taxData = TaxData.Nothing;
        TaxNumber? number = null;
        if (request.Fields.ContainsKey(RouteValues.TaxNumberField))
        {
            number = request.Services.GetRequiredService<ITaxRule>().Read(RouteValues.TextOf(request, RouteValues.TaxNumberField));
            if (number is null)
            {
                return new($"{RouteValues.Field(RouteValues.TaxNumberField)} is no tax number that the tax rule of the bank reads.");
            }
        }

        TaxRate? rate = null;
        if (request.Fields.ContainsKey(RouteValues.ChosenRateField) && !TaxRate.TryRead(RouteValues.TextOf(request, RouteValues.ChosenRateField), out rate))
        {
            return new($"{RouteValues.Field(RouteValues.ChosenRateField)} is no tax rate: it is a percentage from 0 to 100, with at most two decimal places.");
        }

        taxData = new TaxData(number, rate, request.Fields[RouteValues.ExemptField].GetBoolean());
        return null;
    }

    private sealed record TaxDataBody(
        string Outcome,
        string CustomerNumber,
        string CustomerKind,
        string TaxRule,
        IReadOnlyList<RecordBody> TaxData,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? HoldsNow,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Treatment,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rate);

    /// <summary>A tax data record on the wire. One that was replaced says by which, and one that another follows says to which date it holds.</summary>
    private sealed record RecordBody(
        int TaxDataNumber,
        string HoldsFromDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HoldsToDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ReplacedBy,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaxNumber,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChosenRate,
        bool Exempt,
        string SetOnDate,
        string SetBy,
        string SetDateTime)
    {
        public static RecordBody Of(CustomerTaxData record, TaxDataSpan span) => new(
            record.Number.Value,
            record.HoldsFrom.ToString(),
            (span as TaxDataSpan.HoldsTo)?.LastDate.ToString(),
            (span as TaxDataSpan.ReplacedBy)?.Number.Value,
            record.TaxData.TaxNumber?.Value,
            record.TaxData.ChosenRate?.ToString(),
            record.TaxData.Exempt,
            record.SetOn.ToString(),
            record.SetBy,
            InstantText.Of(record.SetAt));
    }
}
