using MyBank.Platform.Operator;

namespace MyBank.Core.Products;

/// <summary>
/// The operator routes of products and their rates (PE1 R21, ADR 0007 point 43): one public table, which bank-api hands to the operator frame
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
                new(RouteValues.DayCountField, required: false, OperatorFieldType.String),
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

    private static Task<OperatorAnswer> OpenProduct(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ReadProducts(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ReadProduct(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ChangeRates(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();

    private static Task<OperatorAnswer> ReadRates(OperatorRequest request, CancellationToken cancellationToken) => throw new NotImplementedException();
}
