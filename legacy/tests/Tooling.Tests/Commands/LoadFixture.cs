using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// What the tests of <c>load</c> share (LG2, "Test list"): a password store with the api password, and a Fineract
/// that answers from one of the two sets of canned responses. After each test it checks what holds in every test of
/// the load: no request carried an <c>Idempotency-Key</c> (R17).
/// </summary>
public abstract class LoadFixture : CommandFixture
{
    public static readonly string[] Currencies = ["NZD", "USD"];

    /// <summary>The reads of R12 from the image, as method and path.</summary>
    public static IEnumerable<string> ImageReads => FakeFineract.Reads.Concat(FakeFineract.CodeReads).Select(path => "GET " + path);

    /// <summary>The reads of R12 from the loaded bank, the four products' own included.</summary>
    public static IEnumerable<string> LoadedReads =>
        FakeFineract.Reads.Concat(Enumerable.Range(1, 4).Select(id => $"/savingsproducts/{id}")).Concat(FakeFineract.CodeReads).Select(path => "GET " + path);

    /// <summary>The 27 writes of a load of the image, as method and path, in the order of R14.</summary>
    public static IEnumerable<string> AllWrites =>
    [
        "PUT /configurations/name/enable-business-date",
        "PUT /currencies",
        .. Enumerable.Repeat("POST /glaccounts", 16),
        .. Enumerable.Repeat("POST /taxes/component", 2),
        .. Enumerable.Repeat("POST /taxes/group", 2),
        .. Enumerable.Repeat("POST /savingsproducts", 4),
        "POST /codes/1/codevalues",
    ];

    protected FakeFineract Fineract { get; set; } = null!;

    [SetUp]
    public void MakeStoreAndFineract()
    {
        Store.Get(PasswordName.Api);
        Fineract = FakeFineract.Image(Network);
    }

    [TearDown]
    public void NoIdempotencyKey()
    {
        Assert.That(Network.Sent.Where(sent => sent.Header("Idempotency-Key") is not null), Is.Empty);
    }

    protected Task<int> Load() => Run("load");

    /// <summary>R3's table, once for each currency, by code and name.</summary>
    public static IEnumerable<(string Code, string Name, int Type)> Chart =>
        from currency in Currencies
        from row in new[]
        {
            ("1010", "Settlement", 1), ("1900", "Not used, asset", 1), ("2010", "Customer deposits", 2),
            ("2030", "Withholding tax payable", 2), ("2900", "Not used, liability", 2), ("4900", "Not used, income", 4),
            ("5010", "Interest expense", 5), ("5900", "Not used, expense", 5),
        }
        select ($"{row.Item1}-{currency}", $"{row.Item2} ({currency})", row.Item3);

    /// <summary>The body that creates a GL account, as the LG2 spec gives it.</summary>
    public static JsonNode GlAccountBody(string code, string name, int type) => JsonNode.Parse(
        $$"""{"glCode":"{{code}}","name":"{{name}}","type":{{type}},"usage":1,"manualEntriesAllowed":false}""")!;

    /// <summary>The body that creates a tax component.</summary>
    public static JsonNode TaxComponentBody(string currency, long creditAccountId) => JsonNode.Parse(
        $$"""{"name":"Withholding tax 17.5% ({{currency}})","percentage":17.5,"creditAccountType":2,"creditAccountId":{{creditAccountId}},"startDate":"2009-01-01","dateFormat":"yyyy-MM-dd","locale":"en"}""")!;

    /// <summary>The body that creates a tax group.</summary>
    public static JsonNode TaxGroupBody(string currency, long componentId) => JsonNode.Parse(
        $$"""{"name":"Withholding tax ({{currency}})","taxComponents":[{"taxComponentId":{{componentId}},"startDate":"2009-01-01"}],"dateFormat":"yyyy-MM-dd","locale":"en"}""")!;

    /// <summary>
    /// The body that creates a product, given the ids of the GL accounts of its currency in the order of R3's table
    /// and the id of its tax group, or null for a corporate product.
    /// </summary>
    public static JsonNode ProductBody(string shortName, string name, string currency, string rate, long[] gl, long? taxGroupId)
    {
        var body = JsonNode.Parse($$"""
            {
              "name": "{{name}}", "shortName": "{{shortName}}", "currencyCode": "{{currency}}", "digitsAfterDecimal": 2,
              "nominalAnnualInterestRate": {{rate}},
              "interestCompoundingPeriodType": 4, "interestPostingPeriodType": 4, "interestCalculationType": 1,
              "interestCalculationDaysInYearType": 365, "accountingRule": 2,
              "savingsReferenceAccountId": {{gl[0]}}, "savingsControlAccountId": {{gl[2]}},
              "interestOnSavingsAccountId": {{gl[6]}}, "overdraftPortfolioControlId": {{gl[1]}},
              "transfersInSuspenseAccountId": {{gl[4]}}, "incomeFromFeeAccountId": {{gl[5]}},
              "incomeFromPenaltyAccountId": {{gl[5]}}, "incomeFromInterestId": {{gl[5]}}, "writeOffAccountId": {{gl[7]}},
              "locale": "en"
            }
            """)!.AsObject();
        if (taxGroupId is { } group)
        {
            body["withHoldTax"] = true;
            body["taxGroupId"] = group;
        }

        return body;
    }

    /// <summary>The body of a request, as JSON.</summary>
    public static JsonNode? Body(SentRequest sent) => sent.Body is null ? null : JsonNode.Parse(sent.Body);
}
