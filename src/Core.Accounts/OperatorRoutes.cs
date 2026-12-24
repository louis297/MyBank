using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Accounts;

/// <summary>
/// The operator routes of customers and accounts (CL2 R16, CL7 R21, CL4 R14, ADR 0007 point 43): one public table, which bank-api hands to the operator frame
/// beside that of the ledger. Core.Accounts maps none of them itself. A POST that opens something has a request id, and is harmless to
/// repeat by it. One that posts is harmless to repeat by its posting reference.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R7 and R8: opens a customer, and reads one with its accounts.
        new(
            "POST",
            "/operator/core/customers",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.CustomerKindField, required: true, OperatorFieldType.String),
                new(RouteValues.NameField, required: true, OperatorFieldType.String),
            ],
            OpenCustomer),
        new("GET", "/operator/core/customers/{customerNumber}", [], ReadCustomer),

        // R12 and R13: opens an account of a customer, and reads one.
        new(
            "POST",
            "/operator/core/accounts",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.CustomerNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.CurrencyField, required: true, OperatorFieldType.String),
                new(RouteValues.GlAccountNumberField, required: true, OperatorFieldType.String),
            ],
            OpenAccount),
        new("GET", "/operator/core/accounts/{accountNumber}", [], ReadAccount),
        .. PostingRoutes.Table,
        .. ValueDateBalanceRoutes.Table,
    ];

    private static async Task<OperatorAnswer> OpenCustomer(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        if (!CustomerKinds.TryOf(RouteValues.TextOf(request, RouteValues.CustomerKindField), out var kind))
        {
            return RouteValues.NoCustomerKind();
        }

        if (!CustomerName.TryOf(RouteValues.TextOf(request, RouteValues.NameField), out var name))
        {
            return RouteValues.NoName();
        }

        var opening = request.Services.GetRequiredService<CustomerOpening>();
        return await opening.Open(id, new CustomerContent(kind, name), AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            OpenCustomerOutcome.Opened opened => new OperatorAnswer.Result(new { outcome = "opened", customerNumber = opened.Number.Value }),
            OpenCustomerOutcome.AlreadyOpened opened => new OperatorAnswer.Result(new { outcome = "alreadyOpened", customerNumber = opened.Number.Value }),
            OpenCustomerOutcome.Refused refused => Refused(refused.Reason),
            OpenCustomerOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadCustomer(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!CustomerNumber.TryOf(request.Values[RouteValues.CustomerNumberField], out var number))
        {
            return RouteValues.NoCustomerNumber(RouteValues.InPath(RouteValues.CustomerNumberField));
        }

        return await request.Services.GetRequiredService<CustomerReading>().Read(number, cancellationToken) is { } customer
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                customerNumber = customer.Number.Value,
                customerKind = customer.Content.Kind.Word(),
                name = customer.Content.Name.Value,
                openedDate = customer.OpenedOn.ToString(),
                openedBy = customer.OpenedBy,
                openedDateTime = InstantText.Of(customer.OpenedAt),
                accounts = customer.Accounts.Select(account => new
                {
                    accountNumber = account.Number.Value,
                    currency = account.Currency.Code,
                    openedDate = account.OpenedOn.ToString(),
                }),
            })
            : new OperatorAnswer.Result(new { outcome = "unknownCustomer" });
    }

    private static async Task<OperatorAnswer> OpenAccount(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        if (!CustomerNumber.TryOf(RouteValues.TextOf(request, RouteValues.CustomerNumberField), out var customer))
        {
            return RouteValues.NoCustomerNumber(RouteValues.Field(RouteValues.CustomerNumberField));
        }

        if (!Currency.TryFromCode(RouteValues.TextOf(request, RouteValues.CurrencyField), out var currency))
        {
            return RouteValues.NoCurrency();
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.GlAccountNumberField), out var glAccount))
        {
            return RouteValues.NoGlAccountNumber();
        }

        var opening = request.Services.GetRequiredService<AccountOpening>();
        return await opening.Open(id, new AccountContent(customer, currency, glAccount), AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            OpenAccountOutcome.Opened opened => new OperatorAnswer.Result(new { outcome = "opened", accountNumber = opened.Number.Value }),
            OpenAccountOutcome.AlreadyOpened opened => new OperatorAnswer.Result(new { outcome = "alreadyOpened", accountNumber = opened.Number.Value }),
            OpenAccountOutcome.Refused refused => Refused(refused.Reason),
            OpenAccountOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadAccount(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (request.Services.GetRequiredService<IAccountNumberRule>().Read(request.Values[RouteValues.AccountNumberField]) is not { } number)
        {
            return RouteValues.NoAccountNumber(RouteValues.InPath(RouteValues.AccountNumberField));
        }

        return await request.Services.GetRequiredService<AccountReading>().Read(number, cancellationToken) is { } account
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = account.Number.Value,
                accountId = account.Id.ToString(),
                customerNumber = account.Content.Customer.Value,
                currency = account.Content.Currency.Code,
                glAccountNumber = account.Content.GlAccount.Value,
                openedDate = account.OpenedOn.ToString(),
                openedBy = account.OpenedBy,
                openedDateTime = InstantText.Of(account.OpenedAt),
                balance = AmountBody.Of(account.Balance.Kept),
                availableBalance = AmountBody.Of(account.Balance.Available),
                lastLineNumber = account.Balance.LastLineNumber,
            })
            : new OperatorAnswer.Result(new { outcome = "unknownAccount" });
    }

    /// <summary>A refusal on the wire. Only a wrong currency has a field beside the reason: the currency of the GL account.</summary>
    private static OperatorAnswer.Result Refused(OpeningRefusal reason) => new(reason is OpeningRefusal.WrongCurrency wrong
        ? new { outcome = "refused", reason = reason.Word, currency = wrong.Currency.Code }
        : new { outcome = "refused", reason = reason.Word });
}
