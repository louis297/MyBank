using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R12, R18: reading what Fineract holds, and saying of each piece whether it is as ruled.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ReferenceReaderTests
{
    private readonly CannedHandler _network = new();

    private static readonly string[] CheckedSettings =
    [
        "maker-checker", "rounding-mode", "savings-interest-posting-current-period-end",
        "allow-backdated-transaction-before-interest-posting", "enable-auto-generated-external-id",
    ];

    private Task<Reading> Read() =>
        ReferenceReader.Read(new FineractClient(_network, TimeProvider.System, FineractAddress.Api, "default", "mifos", "Canned-Password-1"));

    private static IEnumerable<PieceReading> Of(Reading reading, PieceKind kind) => reading.Of(kind);

    [Test]
    public async Task The_reads_of_R12_come_in_order_and_then_each_product_found_by_its_key()
    {
        var fineract = FakeFineract.Loaded(_network);

        await Read();

        Assert.That(fineract.Requests, Is.EqualTo(FakeFineract.Reads.Select(path => "GET " + path)
            .Concat(new[] { "GET /savingsproducts/1", "GET /savingsproducts/2", "GET /savingsproducts/3", "GET /savingsproducts/4" })
            .Concat(FakeFineract.CodeReads.Select(path => "GET " + path))));
    }

    [Test]
    public async Task From_the_image_the_selection_differs_the_business_date_is_off_the_checks_hold_and_every_piece_is_missing()
    {
        var fineract = FakeFineract.Image(_network);

        var reading = await Read();

        var currencies = reading[PieceKind.Currencies, "currencies"];
        Assert.That(currencies.State, Is.EqualTo(PieceState.Different));
        Assert.That(currencies.Refused, Is.False);
        var businessDate = reading[PieceKind.Setting, "enable-business-date"];
        Assert.That(businessDate.State, Is.EqualTo(PieceState.Different));
        Assert.That(businessDate.Differences, Is.EqualTo(new[] { new Difference("enabled", "true", "false") }));
        Assert.That(businessDate.Refused, Is.False);
        foreach (var name in CheckedSettings)
        {
            Assert.That(reading[PieceKind.Setting, name].State, Is.EqualTo(PieceState.AsRuled), name);
        }

        Assert.That(reading[PieceKind.WorkingDays, "working days"].State, Is.EqualTo(PieceState.AsRuled));
        Assert.That(reading[PieceKind.Holidays, "holidays"].State, Is.EqualTo(PieceState.AsRuled));
        Assert.That(reading[PieceKind.Offices, "offices"].State, Is.EqualTo(PieceState.AsRuled));
        Assert.That(Of(reading, PieceKind.GlAccount).Select(piece => piece.Key), Is.EqualTo(ReferenceData.GlAccounts.Select(account => account.Code)));
        Assert.That(Of(reading, PieceKind.TaxComponent).Count(), Is.EqualTo(2));
        Assert.That(Of(reading, PieceKind.TaxGroup).Count(), Is.EqualTo(2));
        Assert.That(Of(reading, PieceKind.Product).Select(piece => piece.Key), Is.EqualTo(new[] { "SNZD", "SUSD", "CNZD", "CUSD" }));
        Assert.That(Of(reading, PieceKind.CodeValue).Select(piece => piece.Key), Is.EqualTo(new[] { "IRD number" }));
        foreach (var kind in new[] { PieceKind.GlAccount, PieceKind.TaxComponent, PieceKind.TaxGroup, PieceKind.Product, PieceKind.CodeValue })
        {
            Assert.That(Of(reading, kind).Select(piece => piece.State), Has.All.EqualTo(PieceState.Missing), kind.ToString());
        }

        Assert.That(reading.Refused, Is.Empty);
        Assert.That(fineract.Requests, Is.EqualTo(FakeFineract.Reads.Concat(FakeFineract.CodeReads).Select(path => "GET " + path)));
    }

    [Test]
    public async Task From_the_loaded_bank_every_piece_is_as_ruled_and_the_ids_are_found()
    {
        FakeFineract.Loaded(_network);

        var reading = await Read();

        Assert.That(reading.Pieces.Where(piece => piece.State != PieceState.AsRuled).Select(piece => $"{piece.Key}: {string.Join("; ", piece.Differences)}"), Is.Empty);
        Assert.That(reading.Pieces, Has.Count.EqualTo(1 + 6 + 3 + 16 + 2 + 2 + 4 + 1));
        Assert.That(reading[PieceKind.GlAccount, "2030-NZD"].Id, Is.EqualTo(4));
        Assert.That(reading[PieceKind.GlAccount, "5900-USD"].Id, Is.EqualTo(16));
        Assert.That(reading[PieceKind.TaxComponent, "Withholding tax 17.5% (USD)"].Id, Is.EqualTo(2));
        Assert.That(reading[PieceKind.TaxGroup, "Withholding tax (NZD)"].Id, Is.EqualTo(1));
        Assert.That(reading[PieceKind.Product, "CUSD"].Id, Is.EqualTo(4));
    }

    /// <summary>One change to one answer of the loaded bank, and the one piece and field it makes different.</summary>
    public sealed record Change(string Name, Action<FakeFineract> Make, PieceKind Kind, string Key, string Field)
    {
        public override string ToString() => Name;
    }

    private const string NzdComponent = "Withholding tax 17.5% (NZD)";
    private const string NzdGroup = "Withholding tax (NZD)";

    public static IEnumerable<Change> Changes() =>
    [
        new("A GL account with another name", f => f.GlAccount("2010-NZD")["name"] = "Deposits (NZD)", PieceKind.GlAccount, "2010-NZD", "name"),
        new("A GL account of another type", f => f.GlAccount("2010-NZD")["type"]!["id"] = 3, PieceKind.GlAccount, "2010-NZD", "type.id"),
        new("A GL account that takes manual entries", f => f.GlAccount("2010-NZD")["manualEntriesAllowed"] = true, PieceKind.GlAccount, "2010-NZD", "manualEntriesAllowed"),
        new("A GL account that is disabled", f => f.GlAccount("2010-NZD")["disabled"] = true, PieceKind.GlAccount, "2010-NZD", "disabled"),
        new("A GL account of usage header", f => f.GlAccount("2010-NZD")["usage"]!["id"] = 2, PieceKind.GlAccount, "2010-NZD", "usage.id"),
        new("A tax component with 15 percent", f => f.TaxComponent(NzdComponent)["percentage"] = 15, PieceKind.TaxComponent, NzdComponent, "percentage"),
        new("A tax component credited to another GL account", f => f.TaxComponent(NzdComponent)["creditAccount"]!["id"] = 5, PieceKind.TaxComponent, NzdComponent, "creditAccount.id"),
        new("A tax component from another date", f => f.TaxComponent(NzdComponent)["startDate"] = "2010-01-01", PieceKind.TaxComponent, NzdComponent, "startDate"),
        new("A tax group with two components", f => f.TaxGroup(NzdGroup)["taxAssociations"]!.AsArray().Add(FakeFineract.Copy(f.TaxGroup(NzdGroup)["taxAssociations"]![0]!)), PieceKind.TaxGroup, NzdGroup, "taxAssociations"),
        new("A tax group with its component from another date", f => f.TaxGroup(NzdGroup)["taxAssociations"]![0]!["startDate"] = "2010-01-01", PieceKind.TaxGroup, NzdGroup, "taxAssociations[0].startDate"),
        new("A tax group with another component", f => f.TaxGroup(NzdGroup)["taxAssociations"]![0]!["taxComponent"]!["id"] = 2, PieceKind.TaxGroup, NzdGroup, "taxAssociations[0].taxComponent.id"),
        new("A product with three decimal places", f => f.Product("SNZD")["currency"]!["decimalPlaces"] = 3, PieceKind.Product, "SNZD", "currency.decimalPlaces"),
        new("A product in the other currency", f => f.Product("SNZD")["currency"]!["code"] = "USD", PieceKind.Product, "SNZD", "currency.code"),
        new("A product with inMultiplesOf 5", f => f.Product("SNZD")["currency"]!["inMultiplesOf"] = 5, PieceKind.Product, "SNZD", "currency.inMultiplesOf"),
        new("A product with another name", f => f.Product("SNZD")["name"] = "Savings (NZD)", PieceKind.Product, "SNZD", "name"),
        new("A product with another rate", f => f.Product("SNZD")["nominalAnnualInterestRate"] = 3.5m, PieceKind.Product, "SNZD", "nominalAnnualInterestRate"),
        new("A product compounded daily", f => f.Product("SNZD")["interestCompoundingPeriodType"]!["id"] = 1, PieceKind.Product, "SNZD", "interestCompoundingPeriodType.id"),
        new("A product posted quarterly", f => f.Product("SNZD")["interestPostingPeriodType"]!["id"] = 5, PieceKind.Product, "SNZD", "interestPostingPeriodType.id"),
        new("A product on the average daily balance", f => f.Product("SNZD")["interestCalculationType"]!["id"] = 2, PieceKind.Product, "SNZD", "interestCalculationType.id"),
        new("A product with 360 days", f => f.Product("SNZD")["interestCalculationDaysInYearType"]!["id"] = 360, PieceKind.Product, "SNZD", "interestCalculationDaysInYearType.id"),
        new("A product with the accounting rule 3", f => f.Product("SNZD")["accountingRule"]!["id"] = 3, PieceKind.Product, "SNZD", "accountingRule.id"),
        new("A product with one mapping moved", f => f.Product("SNZD")["accountingMappings"]!["writeOffAccount"]!["glCode"] = "5010-NZD", PieceKind.Product, "SNZD", "accountingMappings.writeOffAccount.glCode"),
        new("A product without its tax group", f => f.Product("SNZD").Remove("taxGroup"), PieceKind.Product, "SNZD", "taxGroup.id"),
        new("A product that withholds no tax", f => f.Product("SNZD")["withHoldTax"] = false, PieceKind.Product, "SNZD", "withHoldTax"),
        new("A product with a tax group where it should have none", f => f.Product("CNZD")["taxGroup"] = new JsonObject { ["id"] = 1, ["name"] = NzdGroup }, PieceKind.Product, "CNZD", "taxGroup"),
        new("A product with an overdraft", f => f.Product("SNZD")["allowOverdraft"] = true, PieceKind.Product, "SNZD", "allowOverdraft"),
        new("A product with a minimum balance", f => f.Product("SNZD")["enforceMinRequiredBalance"] = true, PieceKind.Product, "SNZD", "enforceMinRequiredBalance"),
        new("A product with a lien", f => f.Product("SNZD")["lienAllowed"] = true, PieceKind.Product, "SNZD", "lienAllowed"),
        new("A product with a fee on transfers", f => f.Product("SNZD")["withdrawalFeeForTransfers"] = true, PieceKind.Product, "SNZD", "withdrawalFeeForTransfers"),
        new("A product that tracks dormancy", f => f.Product("SNZD")["isDormancyTrackingActive"] = true, PieceKind.Product, "SNZD", "isDormancyTrackingActive"),
        new("A product with a charge", f => f.Product("SNZD")["charges"]!.AsArray().Add(new JsonObject { ["id"] = 1, ["name"] = "Fee" }), PieceKind.Product, "SNZD", "charges"),
        new("maker-checker on", f => f.Setting("maker-checker")["enabled"] = true, PieceKind.Setting, "maker-checker", "enabled"),
        new("rounding-mode with the value 4", f => f.Setting("rounding-mode")["value"] = 4, PieceKind.Setting, "rounding-mode", "value"),
        new("savings-interest-posting-current-period-end on", f => f.Setting("savings-interest-posting-current-period-end")["enabled"] = true, PieceKind.Setting, "savings-interest-posting-current-period-end", "enabled"),
        new("allow-backdated-transaction-before-interest-posting off", f => f.Setting("allow-backdated-transaction-before-interest-posting")["enabled"] = false, PieceKind.Setting, "allow-backdated-transaction-before-interest-posting", "enabled"),
        new("enable-auto-generated-external-id on", f => f.Setting("enable-auto-generated-external-id")["enabled"] = true, PieceKind.Setting, "enable-auto-generated-external-id", "enabled"),
        new("A setting Fineract does not list", f => f.Settings.Remove(f.Setting("maker-checker")), PieceKind.Setting, "maker-checker", "name"),
        new("Working days without Sunday", f => f.Answers["/workingdays"]!["recurrence"] = "FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,TU,WE,TH,FR,SA", PieceKind.WorkingDays, "working days", "recurrence"),
        new("One holiday", f => f.Answers["/holidays?officeId=1"]!.AsArray().Add(new JsonObject { ["id"] = 1, ["name"] = "Christmas" }), PieceKind.Holidays, "holidays", "count"),
        new("A second office", f => f.Answers["/offices"]!.AsArray().Add(new JsonObject { ["id"] = 2, ["name"] = "Branch", ["openingDate"] = new JsonArray(2009, 1, 1) }), PieceKind.Offices, "offices", "count"),
        new("The office opened on another date", f => f.Answers["/offices"]![0]!["openingDate"] = new JsonArray(2010, 1, 1), PieceKind.Offices, "offices", "openingDate"),
    ];

    [TestCaseSource(nameof(Changes))]
    public async Task From_the_loaded_bank_with_one_answer_changed_exactly_that_piece_differs_in_that_field(Change change)
    {
        var fineract = FakeFineract.Loaded(_network);
        change.Make(fineract);

        var reading = await Read();

        var different = reading.Pieces.Where(piece => piece.State != PieceState.AsRuled).ToArray();
        Assert.That(different.Select(piece => (piece.Kind, piece.Key)), Is.EqualTo(new[] { (change.Kind, change.Key) }));
        Assert.That(different[0].State, Is.EqualTo(PieceState.Different));
        Assert.That(different[0].Differences.Select(difference => difference.Field), Is.EqualTo(new[] { change.Field }));
        Assert.That(different[0].Refused, Is.True);
    }

    [Test]
    public async Task A_rate_with_trailing_zeros_and_a_percentage_of_17_50_are_as_ruled()
    {
        var fineract = FakeFineract.Loaded(_network);
        fineract.Product("SNZD")["nominalAnnualInterestRate"] = JsonNode.Parse("3.650000");
        fineract.TaxComponent(NzdComponent)["percentage"] = JsonNode.Parse("17.50");

        var reading = await Read();

        Assert.That(reading[PieceKind.Product, "SNZD"].State, Is.EqualTo(PieceState.AsRuled));
        Assert.That(reading[PieceKind.TaxComponent, NzdComponent].State, Is.EqualTo(PieceState.AsRuled));
    }

    [Test]
    public async Task A_rate_of_3_6500001_is_different()
    {
        var fineract = FakeFineract.Loaded(_network);
        fineract.Product("SNZD")["nominalAnnualInterestRate"] = JsonNode.Parse("3.6500001");

        var reading = await Read();

        var product = reading[PieceKind.Product, "SNZD"];
        Assert.That(product.State, Is.EqualTo(PieceState.Different));
        Assert.That(product.Differences, Is.EqualTo(new[] { new Difference("nominalAnnualInterestRate", "3.65", "3.6500001") }));
    }

    [Test]
    public async Task A_tax_component_whose_credit_account_type_is_equity_is_as_ruled()
    {
        var fineract = FakeFineract.Loaded(_network);
        Assert.That((string?)fineract.TaxComponent(NzdComponent)["creditAccountType"]!["code"], Is.EqualTo("accountType.equity"));

        var reading = await Read();

        Assert.That(reading[PieceKind.TaxComponent, NzdComponent].State, Is.EqualTo(PieceState.AsRuled));
    }

    [Test]
    public async Task A_start_date_given_as_an_array_and_one_given_as_text_are_both_as_ruled()
    {
        var fineract = FakeFineract.Loaded(_network);
        fineract.TaxComponent(NzdComponent)["startDate"] = new JsonArray(2009, 1, 1);
        fineract.TaxGroup(NzdGroup)["taxAssociations"]![0]!["startDate"] = new JsonArray(2009, 1, 1);
        Assert.That((string?)fineract.TaxComponent("Withholding tax 17.5% (USD)")["startDate"], Is.EqualTo("2009-01-01"));

        var reading = await Read();

        Assert.That(reading.Pieces.Where(piece => piece.State != PieceState.AsRuled), Is.Empty);
    }

    [Test]
    public async Task Two_tax_components_of_one_name_are_different_found_twice()
    {
        var fineract = FakeFineract.Loaded(_network);
        var copy = FakeFineract.Copy(fineract.TaxComponent("Withholding tax 17.5% (USD)"));
        copy["id"] = 3;
        fineract.TaxComponents.Add(copy);

        var reading = await Read();

        var component = reading[PieceKind.TaxComponent, "Withholding tax 17.5% (USD)"];
        Assert.That(component.State, Is.EqualTo(PieceState.Different));
        Assert.That(component.Differences, Is.EqualTo(new[] { new Difference("count", "1", "2") }));
        Assert.That(component.Refused, Is.True);
    }

    [Test]
    public async Task Two_GL_accounts_with_one_glCode_are_different_found_twice()
    {
        var fineract = FakeFineract.Loaded(_network);
        var copy = FakeFineract.Copy(fineract.GlAccount("1010-NZD"));
        copy["id"] = 17;
        fineract.GlAccounts.Add(copy);

        var reading = await Read();

        Assert.That(reading[PieceKind.GlAccount, "1010-NZD"].Differences, Is.EqualTo(new[] { new Difference("count", "1", "2") }));
        Assert.That(reading.Pieces.Where(piece => piece.State != PieceState.AsRuled).Select(piece => piece.Key), Is.EqualTo(new[] { "1010-NZD" }));
    }

    [Test]
    public async Task Two_tax_groups_of_one_name_are_different_found_twice()
    {
        var fineract = FakeFineract.Loaded(_network);
        var copy = FakeFineract.Copy(fineract.TaxGroup("Withholding tax (USD)"));
        copy["id"] = 3;
        fineract.TaxGroups.Add(copy);

        var reading = await Read();

        Assert.That(reading[PieceKind.TaxGroup, "Withholding tax (USD)"].Differences, Is.EqualTo(new[] { new Difference("count", "1", "2") }));
    }

    [Test]
    public async Task A_selection_of_NZD_USD_and_EUR_is_different_and_set_not_refused()
    {
        var fineract = FakeFineract.Loaded(_network);
        fineract.SelectedCurrencies.Add(new JsonObject { ["code"] = "EUR", ["name"] = "Euro", ["decimalPlaces"] = 2 });

        var reading = await Read();

        var currencies = reading[PieceKind.Currencies, "currencies"];
        Assert.That(currencies.State, Is.EqualTo(PieceState.Different));
        Assert.That(currencies.Differences, Is.EqualTo(new[] { new Difference("selectedCurrencyOptions", "NZD, USD", "NZD, USD, EUR") }));
        Assert.That(currencies.Refused, Is.False);
    }

    [Test]
    public async Task A_selection_of_USD_and_NZD_in_that_order_is_as_ruled()
    {
        var fineract = FakeFineract.Loaded(_network);
        var nzd = fineract.SelectedCurrencies[0]!;
        fineract.SelectedCurrencies.RemoveAt(0);
        fineract.SelectedCurrencies.Add(nzd);

        var reading = await Read();

        Assert.That(reading[PieceKind.Currencies, "currencies"].State, Is.EqualTo(PieceState.AsRuled));
    }

    [Test]
    public async Task A_piece_the_rules_do_not_have_changes_nothing_in_the_result()
    {
        var fineract = FakeFineract.Loaded(_network);
        var account = FakeFineract.Copy(fineract.GlAccount("1010-NZD"));
        account["id"] = 17;
        account["glCode"] = "1020-NZD";
        account["name"] = "Another (NZD)";
        fineract.GlAccounts.Add(account);
        var product = FakeFineract.Copy(fineract.ProductList[0]!);
        product["id"] = 5;
        product["shortName"] = "XNZD";
        product["name"] = "Another account (NZD)";
        fineract.ProductList.Add(product);

        var reading = await Read();

        Assert.That(reading.Pieces.Where(piece => piece.State != PieceState.AsRuled), Is.Empty);
        Assert.That(reading.Pieces.Select(piece => piece.Key), Has.None.EqualTo("1020-NZD").And.None.EqualTo("XNZD"));
        Assert.That(fineract.Requests, Has.None.EqualTo("GET /savingsproducts/5"));
    }

    [Test]
    public async Task A_refusal_of_a_read_stops_the_reading()
    {
        var fineract = FakeFineract.Loaded(_network);
        fineract.Answers.Remove("/savingsproducts/2");

        var failure = await Assert.CatchAsync<ToolingException>(Read);

        Assert.That(failure!.Message, Does.Contain("/savingsproducts/2").And.Contain("error.msg.resource.not.found"));
    }
}
