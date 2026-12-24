using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Reads;

/// <summary>
/// The operator routes of the balance of an account on a value date (CL4 R14), which are part of <see cref="OperatorRoutes.Table"/>. Neither
/// changes anything.
/// </summary>
internal static class ValueDateBalanceRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R12: as the books stand, and as they stood at the close of a business date.
        new("GET", "/operator/core/accounts/{accountNumber}/balances/{valueDate}", [], AsTheBooksStand),
        new("GET", "/operator/core/accounts/{accountNumber}/balances/{valueDate}/closed-business-dates/{businessDate}", [], AtTheClose),
    ];

    private static async Task<OperatorAnswer> AsTheBooksStand(OperatorRequest request, CancellationToken cancellationToken) =>
        Problem(request, out var number, out var valueDate) is { } problem
            ? problem
            : Answer(await request.Services.GetRequiredService<ValueDateBalanceReading>().AsTheBooksStand(number!, valueDate, cancellationToken));

    private static async Task<OperatorAnswer> AtTheClose(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var number, out var valueDate) is { } problem)
        {
            return problem;
        }

        return RouteValues.TryDate(request.Values[RouteValues.BusinessDateField], out var date)
            ? Answer(await request.Services.GetRequiredService<ValueDateBalanceReading>().AtTheCloseOf(date, number!, valueDate, cancellationToken))
            : RouteValues.NoDate(RouteValues.InPath(RouteValues.BusinessDateField), "business date");
    }

    /// <summary>What is wrong with the two values that both paths have, or null and the values.</summary>
    private static OperatorAnswer.Invalid? Problem(OperatorRequest request, out AccountNumber? number, out BusinessDate valueDate)
    {
        valueDate = default;
        number = request.Services.GetRequiredService<IAccountNumberRule>().Read(request.Values[RouteValues.AccountNumberField]);
        if (number is null)
        {
            return RouteValues.NoAccountNumber(RouteValues.InPath(RouteValues.AccountNumberField));
        }

        return RouteValues.TryDate(request.Values[RouteValues.ValueDateField], out valueDate) ? null : RouteValues.NoDate(RouteValues.InPath(RouteValues.ValueDateField), "value date");
    }

    private static OperatorAnswer.Result Answer(ValueDateBalanceAnswer answer) => new(answer switch
    {
        ValueDateBalanceAnswer.Found found => new BalanceBody(
            "found",
            found.Number.Value,
            found.ValueDate.ToString(),
            found.BusinessDate?.ToString(),
            AmountBody.Of(found.Credits),
            AmountBody.Of(found.Debits),
            AmountBody.Of(found.Balance)),
        ValueDateBalanceAnswer.UnknownAccount => new { outcome = "unknownAccount" },
        ValueDateBalanceAnswer.BeforeOpening its => new { outcome = "valueDateBeforeOpening", openedDate = its.OpenedOn.ToString() },
        ValueDateBalanceAnswer.UnknownBusinessDate => new { outcome = "unknownBusinessDate" },
        ValueDateBalanceAnswer.NotClosed its => new { outcome = "notClosed", businessDate = its.BusinessDate.ToString() },
        ValueDateBalanceAnswer.AfterBusinessDate its => new { outcome = "valueDateAfterBusinessDate", businessDate = its.BusinessDate.ToString() },
        _ => throw new InvalidOperationException($"The read of a balance gave {answer}."),
    });

    /// <summary>The balance on the wire. The business date is there when the balance is that of a close.</summary>
    private sealed record BalanceBody(
        string Outcome,
        string AccountNumber,
        string ValueDate,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BusinessDate,
        AmountBody Credits,
        AmountBody Debits,
        AmountBody Balance);
}
