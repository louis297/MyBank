using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Protection;

/// <summary>The operator routes of the single customer view (PE7 R10), which are part of <see cref="OperatorRoutes.Table"/>. They change nothing, and none names a limit or a protection rule.</summary>
internal static class ProtectionRoutes
{
    private static readonly OperatorAnswer.Result UnknownCustomer = new(new { outcome = "unknownCustomer" });

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R6: the view of one customer.
        new("GET", "/operator/core/customers/{customerNumber}/single-customer-view", [], ReadOne),

        // R7: the views of the customers after a customer number.
        new("GET", "/operator/core/single-customer-views/{afterCustomerNumber}", [], ReadAfter),
    ];

    private static async Task<OperatorAnswer> ReadOne(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CustomerInPathProblem(request, out var customer) is { } problem)
        {
            return problem;
        }

        if (await request.Services.GetRequiredService<SingleCustomerViewReading>().Read(customer!, cancellationToken) is not { } read)
        {
            return UnknownCustomer;
        }

        var view = ViewBody.Of(read.View);
        return new OperatorAnswer.Result(new
        {
            outcome = "found",
            protectionRule = read.Rule,
            limit = AmountBody.Of(read.Limit),
            view.CustomerNumber,
            view.CustomerKind,
            view.CustomerName,
            view.Accounts,
            view.ProtectedDeposits,
            view.Total,
            view.Cover,
            view.Excess,
        });
    }

    private static async Task<OperatorAnswer> ReadAfter(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (RouteValues.CustomerInPathProblem(request, out var after, RouteValues.AfterCustomerNumberField) is { } problem)
        {
            return problem;
        }

        var page = await request.Services.GetRequiredService<SingleCustomerViewReading>().ReadAfter(after!, cancellationToken);
        return new OperatorAnswer.Result(new
        {
            outcome = "found",
            protectionRule = page.Rule,
            limit = AmountBody.Of(page.Limit),
            views = page.Views.Select(ViewBody.Of),
            more = page.More,
        });
    }

    /// <summary>A single customer view on the wire.</summary>
    private sealed record ViewBody(
        string CustomerNumber,
        string CustomerKind,
        string CustomerName,
        IEnumerable<AccountBody> Accounts,
        int ProtectedDeposits,
        AmountBody Total,
        AmountBody Cover,
        AmountBody Excess)
    {
        public static ViewBody Of(SingleCustomerView view) => new(
            view.Customer.Value,
            view.CustomerKind.Word(),
            view.CustomerName.Value,
            view.Accounts.Select(AccountBody.Of),
            view.ProtectedDeposits,
            AmountBody.Of(view.Total),
            AmountBody.Of(view.Cover),
            AmountBody.Of(view.Excess));
    }

    /// <summary>An account of a view on the wire. The three amounts that count are there when it is protected, and the reason when it is not.</summary>
    private sealed record AccountBody(
        string AccountNumber,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ProductCode,
        string State,
        AmountBody Balance,
        AmountBody AccruedInterest,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AccruedThroughDate,
        bool Protected,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? Principal,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? Interest,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AmountBody? ProtectedAmount,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NotProtectedReason)
    {
        public static AccountBody Of(AccountOfAView its)
        {
            var (account, deposit) = (its.Account, its.Deposit as DepositOfAnAccount.Protected);
            return new(
                account.Number.Value,
                account.Product?.Value,
                account.State.Word(),
                AmountBody.Of(account.Balance),
                AmountBody.Of(account.Accrued),
                account.AccruedThrough?.ToString(),
                deposit is not null,
                deposit is null ? null : AmountBody.Of(deposit.Principal),
                deposit is null ? null : AmountBody.Of(deposit.Interest),
                deposit is null ? null : AmountBody.Of(deposit.Amount),
                (its.Deposit as DepositOfAnAccount.NotProtected)?.Reason);
        }
    }
}
