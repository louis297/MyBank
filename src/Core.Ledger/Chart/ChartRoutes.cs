using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>
/// The operator routes of the chart (CL3 R25), which are part of <see cref="OperatorRoutes.Table"/>. Neither POST has a request id: each
/// names a state, so it is harmless to repeat by what it asks for.
/// </summary>
internal static class ChartRoutes
{
    private const string NameField = "name";
    private const string GlAccountTypeField = "glAccountType";
    private const string HasSubledgerField = "hasSubledger";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R7: makes a currency a ledger currency.
        new("POST", "/operator/core/ledger-currencies", [new(RouteValues.CurrencyField, required: true, OperatorFieldType.String)], KeepCurrency),

        // R9 and R10: opens a GL account, and reads the chart.
        new(
            "POST",
            "/operator/core/gl-accounts",
            [
                new(RouteValues.GlAccountNumberField, required: true, OperatorFieldType.String),
                new(NameField, required: true, OperatorFieldType.String),
                new(GlAccountTypeField, required: true, OperatorFieldType.String),
                new(RouteValues.CurrencyField, required: true, OperatorFieldType.String),
                new(HasSubledgerField, required: true, OperatorFieldType.TrueOrFalse),
            ],
            OpenGlAccount),
        new("GET", "/operator/core/gl-accounts", [], ReadChart),

        // R22: the balance of a GL account, as the books stand and as they stood at a close.
        new("GET", "/operator/core/gl-accounts/{glAccountNumber}", [], ReadBalance),
        new("GET", "/operator/core/gl-accounts/{glAccountNumber}/balances/{businessDate}", [], ReadBalanceAtClose),
    ];

    private static async Task<OperatorAnswer> KeepCurrency(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!Currency.TryFromCode(RouteValues.TextOf(request, RouteValues.CurrencyField), out var currency))
        {
            return RouteValues.NoCurrency(RouteValues.Field(RouteValues.CurrencyField));
        }

        return await request.Services.GetRequiredService<CurrencyKeeping>().Keep(currency, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            KeepCurrencyOutcome.Kept => new OperatorAnswer.Result(new { outcome = "kept" }),
            KeepCurrencyOutcome.AlreadyKept => new OperatorAnswer.Result(new { outcome = "alreadyKept" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> OpenGlAccount(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.GlAccountNumberField), out var number))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.Field(RouteValues.GlAccountNumberField));
        }

        if (!GlAccountName.TryOf(RouteValues.TextOf(request, NameField), out var name))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.Field(NameField)} is no text of 1 to {GlAccountName.Longest} characters on one line.");
        }

        if (RouteValues.ValueOf<GlAccountType>(RouteValues.TextOf(request, GlAccountTypeField), StoreWords.Of) is not { } type)
        {
            return new OperatorAnswer.Invalid(
                $"{RouteValues.Field(GlAccountTypeField)} is no type of a GL account: it is one of {string.Join(", ", Enum.GetValues<GlAccountType>().Select(StoreWords.Of))}.");
        }

        if (!Currency.TryFromCode(RouteValues.TextOf(request, RouteValues.CurrencyField), out var currency))
        {
            return RouteValues.NoCurrency(RouteValues.Field(RouteValues.CurrencyField));
        }

        var content = new GlAccountContent(name, type, currency, request.Fields[HasSubledgerField].GetBoolean());
        return await request.Services.GetRequiredService<GlAccountOpening>().Open(number, content, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            OpenGlAccountOutcome.Opened => new OperatorAnswer.Result(new { outcome = "opened" }),
            OpenGlAccountOutcome.AlreadyOpen => new OperatorAnswer.Result(new { outcome = "alreadyOpen" }),
            OpenGlAccountOutcome.OpenOtherwise { Content: var its } => new OperatorAnswer.Result(new
            {
                outcome = "openOtherwise",
                name = its.Name.Value,
                glAccountType = StoreWords.Of(its.Type),
                currency = its.Currency.Code,
                hasSubledger = its.HasSubledger,
            }),
            OpenGlAccountOutcome.NotALedgerCurrency => new OperatorAnswer.Result(new { outcome = "notALedgerCurrency" }),
            OpenGlAccountOutcome.NoSubledgerForType => new OperatorAnswer.Result(new { outcome = "noSubledgerForType" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadChart(OperatorRequest request, CancellationToken cancellationToken)
    {
        var chart = await request.Services.GetRequiredService<ChartReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new
        {
            ledgerCurrencies = chart.Currencies.Select(currency => new
            {
                currency = currency.Currency.Code,
                keptDate = currency.KeptOn.ToString(),
                keptBy = currency.KeptBy,
                keptDateTime = InstantText.Of(currency.KeptAt),
            }),
            glAccounts = chart.GlAccounts.Select(account => new
            {
                glAccountNumber = account.Number.Value,
                name = account.Content.Name.Value,
                glAccountType = StoreWords.Of(account.Content.Type),
                currency = account.Content.Currency.Code,
                hasSubledger = account.Content.HasSubledger,
                openedDate = account.OpenedOn.ToString(),
                openedBy = account.OpenedBy,
                openedDateTime = InstantText.Of(account.OpenedAt),
            }),
        });
    }

    private static async Task<OperatorAnswer> ReadBalance(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!GlAccountNumber.TryOf(request.Values[RouteValues.GlAccountNumberField], out var number))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.InPath(RouteValues.GlAccountNumberField));
        }

        return Result(await request.Services.GetRequiredService<GlAccountBalances>().AsTheBooksStand(number, cancellationToken), closed: null);
    }

    private static async Task<OperatorAnswer> ReadBalanceAtClose(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!GlAccountNumber.TryOf(request.Values[RouteValues.GlAccountNumberField], out var number))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.InPath(RouteValues.GlAccountNumberField));
        }

        if (!RouteValues.TryDate(request.Values[RouteValues.BusinessDateField], out var date))
        {
            return RouteValues.NoDate(RouteValues.InPath(RouteValues.BusinessDateField));
        }

        return Result(await request.Services.GetRequiredService<GlAccountBalances>().AtTheCloseOf(date, number, cancellationToken), date);
    }

    private static OperatorAnswer.Result Result(GlAccountBalanceAnswer answer, BusinessDate? closed) => new(answer switch
    {
        GlAccountBalanceAnswer.Found found => BalanceBody.Of(found, closed),
        GlAccountBalanceAnswer.UnknownGlAccount => new { outcome = "unknownGlAccount" },
        GlAccountBalanceAnswer.UnknownBusinessDate => new { outcome = "unknownBusinessDate" },
        GlAccountBalanceAnswer.NotClosed not => new { outcome = "notClosed", businessDate = not.BusinessDate.ToString() },
        _ => throw new InvalidOperationException($"The read of a balance gave {answer}."),
    });

    /// <summary>A GL account with its figures on the wire. The date is there for the figures at a close.</summary>
    private sealed record BalanceBody(
        string Outcome,
        string GlAccountNumber,
        string Name,
        string GlAccountType,
        string Currency,
        bool HasSubledger,
        string OpenedDate,
        string OpenedBy,
        string OpenedDateTime,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BusinessDate,
        AmountBody Debits,
        AmountBody Credits,
        AmountBody Balance)
    {
        public static BalanceBody Of(GlAccountBalanceAnswer.Found found, BusinessDate? closed) => new(
            "found",
            found.Account.Number.Value,
            found.Account.Content.Name.Value,
            StoreWords.Of(found.Account.Content.Type),
            found.Account.Content.Currency.Code,
            found.Account.Content.HasSubledger,
            found.Account.OpenedOn.ToString(),
            found.Account.OpenedBy,
            InstantText.Of(found.Account.OpenedAt),
            closed?.ToString(),
            AmountBody.Of(found.Debits),
            AmountBody.Of(found.Credits),
            AmountBody.Of(found.Balance));
    }
}
