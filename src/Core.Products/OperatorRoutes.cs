using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Rates;
using MyBank.Core.Products.Reads;
using MyBank.Platform.Operator;
using MyBank.Primitives;

namespace MyBank.Core.Products;

/// <summary>
/// The operator routes of products and their rates (PE1 R21, PE2 R33, PE4 R25, PE5 R17, ADR 0007 point 43): one public table, which bank-api hands to the operator frame
/// beside those of the ledger and the accounts. Core.Products maps none of them itself. The opening of a product is harmless to repeat by what
/// it asks for, and a change of rates by its request id.
/// </summary>
public static class OperatorRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R7 and R8: opens a product, and reads every product and one with its rates.
        new(
            "POST",
            "/operator/core/products",
            [
                new(RouteValues.ProductCodeField, required: true, OperatorFieldType.String),
                new(RouteValues.NameField, required: true, OperatorFieldType.String),
                new(RouteValues.CurrencyField, required: true, OperatorFieldType.String),
                new(RouteValues.GlAccountNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.PaysInterestField, required: true, OperatorFieldType.TrueOrFalse),
                new(RouteValues.InterestExpenseGlAccountNumberField, required: false, OperatorFieldType.String),
                new(RouteValues.InterestPayableGlAccountNumberField, required: false, OperatorFieldType.String),
                new(RouteValues.TaxPayableGlAccountNumberField, required: false, OperatorFieldType.String),
                new(RouteValues.DayCountField, required: false, OperatorFieldType.String),
                new(RouteValues.DormancyPeriodDaysField, required: false, OperatorFieldType.WholeNumber),
                new(RouteValues.TiersField, required: false, OperatorFieldType.List),
            ],
            OpenProduct),
        new("GET", "/operator/core/products", [], ReadProducts),
        new("GET", "/operator/core/products/{productCode}", [], ReadProduct),

        // R12: changes the rates from a later business date on.
        new(
            "POST",
            "/operator/core/products/{productCode}/rate-sets",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.HoldsFromDateField, required: true, OperatorFieldType.String),
                new(RouteValues.TiersField, required: true, OperatorFieldType.List),
            ],
            ChangeRates),

        // R13: reads the rates on a business date.
        new("GET", "/operator/core/products/{productCode}/rates/{businessDate}", [], ReadRates),
    ];

    private static async Task<OperatorAnswer> OpenProduct(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!ProductCode.TryOf(RouteValues.TextOf(request, RouteValues.ProductCodeField), out var code))
        {
            return RouteValues.NoProductCode(RouteValues.Field(RouteValues.ProductCodeField));
        }

        if (ContentProblem(request, out var content) is { } problem)
        {
            return problem;
        }

        return await request.Services.GetRequiredService<ProductOpening>().Open(code, content!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            OpenProductOutcome.Opened => new OperatorAnswer.Result(new { outcome = "opened" }),
            OpenProductOutcome.AlreadyOpen => new OperatorAnswer.Result(new { outcome = "alreadyOpen" }),
            OpenProductOutcome.OpenOtherwise otherwise => new OperatorAnswer.Result(OpenOtherwiseBody.Of(otherwise.Content)),
            OpenProductOutcome.Refused refused => Refused(refused.Reason),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadProducts(OperatorRequest request, CancellationToken cancellationToken)
    {
        var products = await request.Services.GetRequiredService<ProductReading>().Read(cancellationToken);
        return new OperatorAnswer.Result(new { products = products.Select(ProductBody.Of) });
    }

    private static async Task<OperatorAnswer> ReadProduct(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryCodeOfPath(request, out var code, out var problem))
        {
            return problem;
        }

        return await request.Services.GetRequiredService<ProductReading>().Read(code, cancellationToken) is { } product
            ? new OperatorAnswer.Result(ProductBody.Of(product))
            : UnknownProduct();
    }

    private static async Task<OperatorAnswer> ChangeRates(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryCodeOfPath(request, out var code, out var inPath))
        {
            return inPath;
        }

        if (!RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        if (!RouteValues.TryDate(RouteValues.TextOf(request, RouteValues.HoldsFromDateField), out var holdsFrom))
        {
            return RouteValues.NoDate(RouteValues.Field(RouteValues.HoldsFromDateField));
        }

        if (RouteValues.TiersProblem(request, out var tiers) is { } problem)
        {
            return problem;
        }

        var changing = request.Services.GetRequiredService<RateChanging>();
        return await changing.Change(id, new RateChange(code, holdsFrom, tiers!), AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            ChangeRatesOutcome.Changed changed => new OperatorAnswer.Result(new { outcome = "changed", rateSetNumber = changed.Number.Value }),
            ChangeRatesOutcome.AlreadyChanged changed => new OperatorAnswer.Result(new { outcome = "alreadyChanged", rateSetNumber = changed.Number.Value }),
            ChangeRatesOutcome.Refused refused => Refused(refused.Reason),
            ChangeRatesOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadRates(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!TryCodeOfPath(request, out var code, out var problem))
        {
            return problem;
        }

        if (!RouteValues.TryDate(request.Values[RouteValues.BusinessDateField], out var date))
        {
            return RouteValues.NoDate(RouteValues.InPath(RouteValues.BusinessDateField));
        }

        return await request.Services.GetRequiredService<RatesReading>().Read(code, date, cancellationToken) switch
        {
            ReadRatesOutcome.Found found => new OperatorAnswer.Result(RatesBody.Of(found.Rates, date)),
            ReadRatesOutcome.NotOpenOnDate its => new OperatorAnswer.Result(new { outcome = "notOpenOnDate", openedDate = its.OpenedOn.ToString() }),
            _ => UnknownProduct(),
        };
    }

    /// <summary>What is wrong with what the body says of a product, or null and the content (R6, R7, PE5 R4).</summary>
    private static OperatorAnswer.Invalid? ContentProblem(OperatorRequest request, out ProductContent? content)
    {
        content = null;
        if (!ProductName.TryOf(RouteValues.TextOf(request, RouteValues.NameField), out var name))
        {
            return RouteValues.NoName();
        }

        if (!Currency.TryFromCode(RouteValues.TextOf(request, RouteValues.CurrencyField), out var currency))
        {
            return RouteValues.NoCurrency();
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.GlAccountNumberField), out var glAccount))
        {
            return RouteValues.NoGlAccountNumber();
        }

        DormancyPeriod? dormancyPeriod = null;
        if (request.Fields.TryGetValue(RouteValues.DormancyPeriodDaysField, out var days) && !DormancyPeriod.TryOf(days.GetInt64(), out dormancyPeriod))
        {
            return RouteValues.NoDormancyPeriod();
        }

        var paysInterest = request.Fields[RouteValues.PaysInterestField].GetBoolean();
        foreach (var field in new[]
        {
            RouteValues.InterestExpenseGlAccountNumberField, RouteValues.InterestPayableGlAccountNumberField, RouteValues.TaxPayableGlAccountNumberField, RouteValues.DayCountField,
            RouteValues.TiersField,
        })
        {
            if (request.Fields.ContainsKey(field) != paysInterest)
            {
                return new($"{RouteValues.Field(field)} must {(paysInterest ? "be there for a product that pays interest" : "not be there for a product that pays none")}.");
            }
        }

        if (!paysInterest)
        {
            content = ProductContent.Of(name, currency, glAccount, paysInterest: false, dormancyPeriod: dormancyPeriod);
            return null;
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.InterestExpenseGlAccountNumberField), out var interestExpense))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.InterestExpenseGlAccountNumberField);
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.InterestPayableGlAccountNumberField), out var interestPayable))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.InterestPayableGlAccountNumberField);
        }

        if (!GlAccountNumber.TryOf(RouteValues.TextOf(request, RouteValues.TaxPayableGlAccountNumberField), out var taxPayable))
        {
            return RouteValues.NoGlAccountNumber(RouteValues.TaxPayableGlAccountNumberField);
        }

        if (taxPayable == interestExpense || taxPayable == interestPayable)
        {
            return new($"{RouteValues.Field(RouteValues.TaxPayableGlAccountNumberField)} is a GL account of the interest of the product: its tax payable is another.");
        }

        if (!DayCountWord.TryOf(RouteValues.TextOf(request, RouteValues.DayCountField), out var dayCount))
        {
            return RouteValues.NoDayCount();
        }

        if (RouteValues.TiersProblem(request, out var tiers) is { } problem)
        {
            return problem;
        }

        return ProductContent.TryOf(name, currency, glAccount, paysInterest: true, dayCount, tiers, new(interestExpense, interestPayable), taxPayable, dormancyPeriod, out content)
            ? null
            : new($"{RouteValues.Field(RouteValues.TiersField)} is in {tiers!.Currency.Code}: the tiers of a product are in its currency.");
    }

    private static bool TryCodeOfPath(OperatorRequest request, [NotNullWhen(true)] out ProductCode? code, [NotNullWhen(false)] out OperatorAnswer? problem)
    {
        problem = ProductCode.TryOf(request.Values[RouteValues.ProductCodeField], out code) ? null : RouteValues.NoProductCode(RouteValues.InPath(RouteValues.ProductCodeField));
        return problem is null;
    }

    private static OperatorAnswer.Result UnknownProduct() => new(new { outcome = "unknownProduct" });

    /// <summary>A refusal on the wire: its reason, with what was found.</summary>
    private static OperatorAnswer.Result Refused(ProductRefusal reason) => new(reason switch
    {
        ProductRefusal.WrongCurrency its => new { outcome = "refused", reason = its.Word, currency = its.Currency.Code },
        ProductRefusal.InterestGlAccount its => new { outcome = "refused", reason = its.Word, glAccountNumber = its.GlAccount.Value, found = its.Found.Word() },
        ProductRefusal.TaxGlAccount its => new { outcome = "refused", reason = its.Word, glAccountNumber = its.GlAccount.Value, found = its.Found.Word() },
        ProductRefusal.NotAfterBusinessDate its => new { outcome = "refused", reason = its.Word, businessDate = its.BusinessDate.ToString() },
        _ => (object)new { outcome = "refused", reason = reason.Word },
    });
}
