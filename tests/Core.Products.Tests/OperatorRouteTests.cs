using System.Net;
using System.Text.Json;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R21, PE2 R33, PE4 R25 and PE5 R17: the five operator routes of products and their rates, in the operator frame. Ana is the operator.</summary>
public sealed class OperatorRouteTests : ProductsFixture
{
    private const string Path = "/operator/core/products";

    /// <summary>One tier from zero at 3.65, on the wire.</summary>
    private const string OneOnTheWire = """[{"fromAmount":{"amount":"0.00","currency":"NZD"},"annualRate":"3.65"}]""";

    /// <summary>The GL accounts of interest and of tax that the test opened, as the fields of a product.</summary>
    private string TheThree =>
        $"\"interestExpenseGlAccountNumber\":\"{Interest().Expense}\",\"interestPayableGlAccountNumber\":\"{Interest().Payable}\",\"taxPayableGlAccountNumber\":\"{Tax()}\"";

    /// <summary>What the opening of a product that pays interest says of it, beside its product code.</summary>
    private string Paying => $""" "paysInterest": true, {TheThree}, "dayCount": "actual365", "tiers": {OneOnTheWire} """;

    private OperatorRouteProgram? _program;

    private OperatorRouteProgram Program => _program ?? throw new InvalidOperationException("The test started no program.");

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task A_product_is_opened_once_and_the_same_opening_finds_it_open()
    {
        await OnTheSharedDatabase();
        await Start();
        var (code, deposits) = (NewCode(), await Deposits());

        await Answers(Program.Post(Path, Opening(code, deposits)), """{"outcome":"opened"}""");
        await Answers(Program.Post(Path, Opening(code, deposits)), """{"outcome":"alreadyOpen"}""");

        Assert.That((await ProductRow(code))!.OpenedBy, Is.EqualTo("ana"));
        Assert.That((await RateSetRows(code)).Single().SetBy, Is.EqualTo("ana"));
    }

    [Test]
    public async Task A_code_that_another_product_has_is_answered_with_what_that_one_was_opened_with()
    {
        await OnTheSharedDatabase();
        await Start();
        var (deposits, savings, plain) = (await Deposits(), NewCode(), NewCode());
        await Answers(Program.Post(Path, Opening(savings, deposits)), """{"outcome":"opened"}""");
        await Answers(Program.Post(Path, Opening(plain, deposits, "Corporate account", """ "paysInterest": false """)), """{"outcome":"opened"}""");

        await Answers(
            Program.Post(Path, Opening(savings, deposits, "Another name")),
            $$"""{"outcome":"openOtherwise","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":true,{{TheThree}},"dayCount":"actual365","tiers":{{OneOnTheWire}}}""");
        await Answers(
            Program.Post(Path, Opening(plain, deposits)),
            $$"""{"outcome":"openOtherwise","name":"Corporate account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":false}""");
    }

    /// <summary>PE5 R17: a product that sets a dormancy period has it on the wire, wherever a product is written, and one that sets none has no such field.</summary>
    [Test]
    public async Task A_dormancy_period_is_taken_and_is_written_after_the_day_count()
    {
        await InFastForward();
        await Start();
        var deposits = await Deposits();
        var (savings, plain) = (ProductCode.Of("SNZD"), ProductCode.Of("CNZD"));
        var opening = Opening(savings, deposits, more: $$"""{{Paying}}, "dormancyPeriodDays": 365 """);

        await Answers(Program.Post(Path, opening), """{"outcome":"opened"}""");
        await Answers(Program.Post(Path, opening), """{"outcome":"alreadyOpen"}""");
        await Answers(
            Program.Post(Path, Opening(plain, deposits, "Corporate account", """ "paysInterest": false, "dormancyPeriodDays": 9999 """)), """{"outcome":"opened"}""");

        await Answers(
            Program.Post(Path, Opening(savings, deposits)),
            $$"""{"outcome":"openOtherwise","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":true,{{TheThree}},"dayCount":"actual365","dormancyPeriodDays":365,"tiers":{{OneOnTheWire}}}""");
        await Answers(
            Program.Get(Path),
            $$"""{"products":[{"productCode":"CNZD","name":"Corporate account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":false,"dormancyPeriodDays":9999,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"},{"productCode":"SNZD","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":true,{{TheThree}},"dayCount":"actual365","dormancyPeriodDays":365,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"}]}""");
        await Answers(
            Program.Get($"{Path}/CNZD"),
            $$"""{"outcome":"found","productCode":"CNZD","name":"Corporate account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":false,"dormancyPeriodDays":9999,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","rateSets":[]}""");
    }

    [Test]
    public async Task Each_refusal_of_a_product_is_a_result_with_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var (code, deposits) = (NewCode(), await Deposits());
        var cash = await Database.OpenGlAccount(GlAccountType.Asset, Nzd, hasSubledger: false, clock: Clock);

        await Answers(
            Program.Post(Path, Opening(code, deposits, more: Paying.Replace("actual365", "actual366", StringComparison.Ordinal))), """{"outcome":"refused","reason":"unknownDayCount"}""");
        await Answers(Program.Post(Path, Opening(code, GlAccountNumber.Of("NO-SUCH"))), """{"outcome":"refused","reason":"unknownGlAccount"}""");
        await Answers(Program.Post(Path, Opening(code, cash)), """{"outcome":"refused","reason":"noSubledger"}""");
        await Answers(Program.Post(Path, Opening(code, await Deposits(Usd))), """{"outcome":"refused","reason":"wrongCurrency","currency":"USD"}""");
        await Answers(
            Program.Post(Path, Opening(code, deposits, more: Paying.Replace($"{Interest().Expense}", $"{Interest(Usd).Expense}", StringComparison.Ordinal))),
            $$"""{"outcome":"refused","reason":"interestGlAccount","glAccountNumber":"{{Interest(Usd).Expense}}","found":"wrongCurrency"}""");
        await Answers(
            Program.Post(Path, Opening(code, deposits, more: Paying.Replace($"{Interest().Payable}", $"{deposits}", StringComparison.Ordinal))),
            $$"""{"outcome":"refused","reason":"interestGlAccount","glAccountNumber":"{{deposits}}","found":"hasSubledger"}""");
        await Answers(
            Program.Post(Path, Opening(code, deposits, more: Paying.Replace($"{Tax()}", $"{Tax(Usd)}", StringComparison.Ordinal))),
            $$"""{"outcome":"refused","reason":"taxGlAccount","glAccountNumber":"{{Tax(Usd)}}","found":"wrongCurrency"}""");
        Assert.That(await ProductRow(code), Is.Null);
    }

    [TestCase(""" "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false """, "productCode")]
    [TestCase(""" "productCode": "snzd", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false """, "productCode")]
    [TestCase(""" "productCode": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false """, "name")]
    [TestCase(""" "productCode": "S", "name": "70+", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false """, "name")]
    [TestCase(""" "productCode": "S", "name": "S \ud83d", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false """, "name")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "XXX", "glAccountNumber": "*", "paysInterest": false """, "currency")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "2010-nzd", "paysInterest": false """, "glAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*" """, "paysInterest")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": "yes" """, "paysInterest")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, +, "tiers": [1] """, "dayCount")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, +, "dayCount": "actual365" """, "tiers")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dayCount": "actual365" """, "dayCount")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "tiers": [1] """, "tiers")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, +, "dayCount": "Actual365", "tiers": [1] """, "dayCount")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "dayCount": "actual365", "tiers": @ """, "interestExpenseGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "tiers": @ """, "interestPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "tiers": @ """, "interestExpenseGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-nzd", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "tiers": @ """, "interestExpenseGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "", "taxPayableGlAccountNumber": "2030-NZD", "dayCount": "actual365", "tiers": @ """, "interestPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "interestExpenseGlAccountNumber": "5010-NZD" """, "interestExpenseGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "interestPayableGlAccountNumber": "2020-NZD" """, "interestPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "dayCount": "actual365", "tiers": @ """, "taxPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2030-nzd", "dayCount": "actual365", "tiers": @ """, "taxPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "2020-NZD", "dayCount": "actual365", "tiers": @ """, "taxPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-NZD", "interestPayableGlAccountNumber": "2020-NZD", "taxPayableGlAccountNumber": "5010-NZD", "dayCount": "actual365", "tiers": @ """, "taxPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "taxPayableGlAccountNumber": "2030-NZD" """, "taxPayableGlAccountNumber")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "holdsFromDate": "2030-01-01" """, "holdsFromDate")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dormancyPeriodDays": 0 """, "dormancyPeriodDays")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dormancyPeriodDays": -1 """, "dormancyPeriodDays")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dormancyPeriodDays": 10000 """, "dormancyPeriodDays")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dormancyPeriodDays": 1.5 """, "dormancyPeriodDays")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": false, "dormancyPeriodDays": "365" """, "dormancyPeriodDays")]
    [TestCase(""" "productCode": "S", "name": "S", "currency": "NZD", "glAccountNumber": "*", "paysInterest": true, +, "dayCount": "actual365", "tiers": @, "dormancyPeriodDays": 0 """, "dormancyPeriodDays")]
    public async Task A_product_outside_its_form_answers_400_and_none_is_opened(string members, string named)
    {
        await InFastForward();
        await Start();
        var deposits = await Deposits();
        var body = members.Replace("*", $"{deposits}", StringComparison.Ordinal).Replace("70+", new string('a', 71), StringComparison.Ordinal)
            .Replace("+", TheThree, StringComparison.Ordinal).Replace("@", OneOnTheWire, StringComparison.Ordinal);

        AssertInvalid(await Program.Post(Path, $"{{{body}}}"), named);

        Assert.That(await Products.Read(CancellationToken.None), Is.Empty);
    }

    [TestCaseSource(nameof(NoTiers))]
    public async Task Tiers_outside_their_form_answer_400_and_neither_open_a_product_nor_change_rates(string tiers, string named)
    {
        await InFastForward();
        await Start();
        var deposits = await Deposits();
        var code = await Product(Savings(deposits));

        AssertInvalid(await Program.Post(Path, Opening(ProductCode.Of("OTHER"), deposits, more: $""" "paysInterest": true, {TheThree}, "dayCount": "actual365", "tiers": {tiers} """)), named);
        AssertInvalid(await Program.Post($"{Path}/{code}/rate-sets", Change(NewRequest(), Day(3), tiers)), named);

        Assert.That(await Products.Read(CancellationToken.None), Has.Count.EqualTo(1));
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
    }

    /// <summary>Tiers that R9 and R10 do not allow, each with the field that the detail names.</summary>
    private static IEnumerable<TestCaseData> NoTiers()
    {
        static TestCaseData Case(string name, string named, params string[] tiers) => new TestCaseData($"[{string.Join(", ", tiers)}]", named).SetArgDisplayNames(name);
        yield return Case("none", "tiers");
        yield return Case("eleven", "tiers", [.. Enumerable.Range(0, 11).Select(at => TierText($"{at}.00"))]);
        yield return Case("the first from 1.00", "tiers", TierText("1.00"));
        yield return Case("the second from the amount of the first", "tiers", TierText("0.00"), TierText("0.00"));
        yield return Case("two currencies", "tiers", TierText("0.00"), TierText("10.00", currency: "USD"));
        yield return Case("an amount that is too fine", "fromAmount.amount", TierText("0.00"), TierText("10.005"));
        yield return Case("an amount below zero", "fromAmount.amount", TierText("-1.00"));
        yield return Case("a currency that is none", "fromAmount.currency", TierText("0.00", currency: "XXX"));
        yield return Case("a rate above 100", "annualRate", TierText("0.00", "\"100.0001\""));
        yield return Case("a rate below zero", "annualRate", TierText("0.00", "\"-1\""));
        yield return Case("a rate that is too fine", "annualRate", TierText("0.00", "\"3.65000\""));
        yield return Case("a rate that is a number", "annualRate", TierText("0.00", "3.65"));
        yield return Case("no rate", "annualRate", """{ "fromAmount": { "amount": "0.00", "currency": "NZD" } }""");
        yield return Case("no amount", "fromAmount", """{ "annualRate": "3.65" }""");
        yield return Case("an amount with no currency", "fromAmount.currency", """{ "fromAmount": { "amount": "0.00" }, "annualRate": "3.65" }""");
        yield return Case("a field that a tier has not", "toAmount", """{ "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "3.65", "toAmount": "1.00" }""");
        yield return Case("no object", "tiers", "1");
    }

    [Test]
    public async Task The_tiers_of_a_product_are_in_its_currency()
    {
        await OnTheSharedDatabase();
        await Start();
        var code = NewCode();

        var tiers = $"[{TierText("0.00", currency: "USD")}]";
        AssertInvalid(await Program.Post(Path, Opening(code, await Deposits(), more: $""" "paysInterest": true, {TheThree}, "dayCount": "actual365", "tiers": {tiers} """)), "tiers");

        Assert.That(await ProductRow(code), Is.Null);
    }

    [Test]
    public async Task Every_product_is_read_in_the_order_of_the_codes()
    {
        await InFastForward();
        await Start();
        var deposits = await Deposits();
        await Answers(Program.Get(Path), """{"products":[]}""");
        await Answers(Program.Post(Path, Opening(ProductCode.Of("SNZD"), deposits)), """{"outcome":"opened"}""");
        await Answers(Program.Post(Path, Opening(ProductCode.Of("CNZD"), deposits, "Corporate account", """ "paysInterest": false """)), """{"outcome":"opened"}""");

        await Answers(
            Program.Get(Path),
            $$"""{"products":[{"productCode":"CNZD","name":"Corporate account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":false,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"},{"productCode":"SNZD","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":true,{{TheThree}},"dayCount":"actual365","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"}]}""");
    }

    [Test]
    public async Task A_product_is_read_with_its_rate_sets()
    {
        await InFastForward();
        await Start();
        var deposits = await Deposits();
        await Answers(Program.Post(Path, Opening(ProductCode.Of("SNZD"), deposits, more: Paying.Replace("\"3.65\"", "\"3.6500\"", StringComparison.Ordinal))), """{"outcome":"opened"}""");
        await Answers(Program.Post(Path, Opening(ProductCode.Of("CNZD"), deposits, more: """ "paysInterest": false """)), """{"outcome":"opened"}""");
        foreach (var (number, date, rate) in new[] { (2, "2027-04-01", "36.5"), (3, "2027-03-20", "4.38"), (4, "2027-04-01", "3.65") })
        {
            await Answers(
                Program.Post($"{Path}/SNZD/rate-sets", Change(NewRequest(), BusinessDate.FromDateOnly(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)), $"[{TierText("0.00", $"\"{rate}\"")}]")),
                $$"""{"outcome":"changed","rateSetNumber":{{number}}}""");
        }

        static string Set(int number, string from, string span, string rate) =>
            $$"""{"rateSetNumber":{{number}},"holdsFromDate":"{{from}}",{{span}}"setDate":"2027-03-01","setBy":"ana","setDateTime":"2027-03-01T02:00:00Z","tiers":{{OneOnTheWire.Replace("3.65", rate, StringComparison.Ordinal)}}}""";
        string[] rateSets =
        [
            Set(1, "2027-03-01", "\"holdsToDate\":\"2027-03-19\",", "3.65"),
            Set(2, "2027-04-01", "\"replacedBy\":4,", "36.5"),
            Set(3, "2027-03-20", "\"holdsToDate\":\"2027-03-31\",", "4.38"),
            Set(4, "2027-04-01", string.Empty, "3.65"),
        ];
        await Answers(
            Program.Get($"{Path}/SNZD"),
            $$"""{"outcome":"found","productCode":"SNZD","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":true,{{TheThree}},"dayCount":"actual365","openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","rateSets":[{{string.Join(',', rateSets)}}]}""");
        await Answers(
            Program.Get($"{Path}/CNZD"),
            $$"""{"outcome":"found","productCode":"CNZD","name":"Savings account","currency":"NZD","glAccountNumber":"{{deposits}}","paysInterest":false,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z","rateSets":[]}""");
    }

    [Test]
    public async Task The_rates_are_changed_once_for_a_request_id()
    {
        await OnTheSharedDatabase();
        await Start();
        var (code, request, tomorrow) = (await Product(Savings(await Deposits())), NewRequest(), Today.AddDays(1));

        await Answers(Program.Post($"{Path}/{code}/rate-sets", Change(request, tomorrow)), """{"outcome":"changed","rateSetNumber":2}""");
        await Answers(Program.Post($"{Path}/{code}/rate-sets", Change(request, tomorrow)), """{"outcome":"alreadyChanged","rateSetNumber":2}""");
        AssertError(await Program.Post($"{Path}/{code}/rate-sets", Change(request, tomorrow.AddDays(1))), HttpStatusCode.Conflict, "requestIdReused");

        var rows = await RateSetRows(code);
        Assert.That(rows, Has.Count.EqualTo(2));
        Assert.That(rows[1].SetBy, Is.EqualTo("ana"));
    }

    [Test]
    public async Task Each_refusal_of_a_change_is_a_result_with_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var deposits = await Deposits();
        var (savings, plain, tomorrow) = (await Product(Savings(deposits)), await Product(Plain(deposits)), Today.AddDays(1));

        Task<(HttpStatusCode Status, string Body)> Post(ProductCode code, string body) => Program.Post($"{Path}/{code}/rate-sets", body);
        await Answers(Post(NewCode(), Change(NewRequest(), tomorrow)), """{"outcome":"refused","reason":"unknownProduct"}""");
        await Answers(Post(plain, Change(NewRequest(), tomorrow)), """{"outcome":"refused","reason":"paysNoInterest"}""");
        await Answers(Post(savings, Change(NewRequest(), tomorrow, $"[{TierText("0.00", currency: "USD")}]")), """{"outcome":"refused","reason":"wrongCurrency","currency":"NZD"}""");
        await Answers(Post(savings, Change(NewRequest(), Today)), """{"outcome":"refused","reason":"notAfterBusinessDate","businessDate":"2030-01-01"}""");
        Assert.That(await RateSetRows(savings), Has.Count.EqualTo(1));
    }

    [TestCase(""" "holdsFromDate": "2030-01-02", "tiers": * """, "requestId")]
    [TestCase(""" "requestId": "abcdefghijklmnopqrstuvwxyzABCDEFGHIJ", "holdsFromDate": "2030-01-02", "tiers": * """, "requestId")]
    [TestCase(""" "requestId": "r-1", "tiers": * """, "holdsFromDate")]
    [TestCase(""" "requestId": "r-1", "holdsFromDate": "2030-02-30", "tiers": * """, "holdsFromDate")]
    [TestCase(""" "requestId": "r-1", "holdsFromDate": "2030-01-02" """, "tiers")]
    [TestCase(""" "requestId": "r-1", "holdsFromDate": "2030-01-02", "tiers": *, "dayCount": "actual365" """, "dayCount")]
    public async Task A_change_outside_its_form_answers_400_and_changes_nothing(string members, string named)
    {
        await OnTheSharedDatabase();
        await Start();
        var code = await Product(Savings(await Deposits()));

        AssertInvalid(await Program.Post($"{Path}/{code}/rate-sets", $"{{{members.Replace("*", OneOnTheWire, StringComparison.Ordinal)}}}"), named);

        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_rates_on_a_business_date_are_read()
    {
        await OnTheSharedDatabase();
        await Start();
        var deposits = await Deposits();
        var (tiered, plain) = (await Product(Savings(deposits, ThreeTiers)), await Product(Plain(deposits)));

        const string Tiers = """[{"fromAmount":{"amount":"0.00","currency":"NZD"},"annualRate":"1.825"},{"fromAmount":{"amount":"10000.00","currency":"NZD"},"annualRate":"3.65"},{"fromAmount":{"amount":"50000.00","currency":"NZD"},"annualRate":"5.475"}]""";
        await Answers(
            Program.Get($"{Path}/{tiered}/rates/2030-01-15"),
            $$"""{"outcome":"found","productCode":"{{tiered}}","businessDate":"2030-01-15","currency":"NZD","paysInterest":true,{{TheThree}},"dayCount":"actual365","days":1,"daysInYear":365,"rateSetNumber":1,"holdsFromDate":"2030-01-01","tiers":{{Tiers}}}""");
        await Answers(
            Program.Get($"{Path}/{plain}/rates/2030-01-15"),
            $$"""{"outcome":"found","productCode":"{{plain}}","businessDate":"2030-01-15","currency":"NZD","paysInterest":false}""");
        await Answers(Program.Get($"{Path}/{tiered}/rates/2029-12-31"), """{"outcome":"notOpenOnDate","openedDate":"2030-01-01"}""");
        await Answers(Program.Get($"{Path}/{NewCode()}/rates/2030-01-15"), """{"outcome":"unknownProduct"}""");
    }

    [Test]
    public async Task A_code_that_no_product_has_is_unknown_and_a_value_of_the_path_outside_its_form_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();
        var code = await Product(Plain(await Deposits()));

        await Answers(Program.Get($"{Path}/{NewCode()}"), """{"outcome":"unknownProduct"}""");
        AssertInvalid(await Program.Get($"{Path}/snzd"), "productCode");
        AssertInvalid(await Program.Post($"{Path}/snzd/rate-sets", Change(NewRequest(), Today.AddDays(1))), "productCode");
        AssertInvalid(await Program.Get($"{Path}/snzd/rates/2030-01-15"), "productCode");
        AssertInvalid(await Program.Get($"{Path}/{code}/rates/2030-13-01"), "businessDate");
        AssertInvalid(await Program.Get($"{Path}/{code}/rates/today"), "businessDate");
    }

    [Test]
    public async Task With_no_business_date_each_post_is_to_be_tried_again_later_and_each_read_gives_its_result()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Posts())
        {
            AssertError(await Program.Post(path, body), HttpStatusCode.ServiceUnavailable, "unavailable");
        }

        await Answers(Program.Get(Path), """{"products":[]}""");
        await Answers(Program.Get($"{Path}/SNZD"), """{"outcome":"unknownProduct"}""");
        await Answers(Program.Get($"{Path}/SNZD/rates/2027-03-01"), """{"outcome":"unknownProduct"}""");
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await InFastForward();
        await Start();
        await Database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true, clock: Clock);
        Program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

        var statuses = new List<HttpStatusCode>();
        foreach (var (path, body) in Posts())
        {
            statuses.Add((await Program.Post(path, body)).Status);
        }

        foreach (var path in new[] { Path, $"{Path}/SNZD", $"{Path}/SNZD/rates/2027-03-01" })
        {
            statuses.Add((await Program.Get(path)).Status);
        }

        Assert.That(statuses, Has.Count.EqualTo(5).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Products.Read(CancellationToken.None), Is.Empty);
    }

    private async Task Start() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);

    /// <summary>One good request for each of the two routes that change something.</summary>
    private (string Path, string Body)[] Posts() =>
    [
        (Path, Opening(ProductCode.Of("SNZD"), GlAccountNumber.Of("2010-NZD"))),
        ($"{Path}/SNZD/rate-sets", Change(NewRequest(), Day(3))),
    ];

    private string Opening(ProductCode code, GlAccountNumber deposits, string name = "Savings account", string? more = null) =>
        $$"""{ "productCode": "{{code}}", "name": "{{name}}", "currency": "NZD", "glAccountNumber": "{{deposits}}", {{more ?? Paying}} }""";

    private static string Change(RequestId request, BusinessDate holdsFrom, string tiers = OneOnTheWire) =>
        $$"""{ "requestId": "{{request}}", "holdsFromDate": "{{holdsFrom}}", "tiers": {{tiers}} }""";

    /// <param name="amount">The amount that the tier begins from.</param>
    /// <param name="rate">Its annual rate, as JSON.</param>
    /// <param name="currency">The code of the currency of the amount.</param>
    private static string TierText(string amount, string rate = "\"3.65\"", string currency = "NZD") =>
        $$"""{ "fromAmount": { "amount": "{{amount}}", "currency": "{{currency}}" }, "annualRate": {{rate}} }""";

    private static async Task Answers(Task<(HttpStatusCode Status, string Body)> request, string body) => Assert.That(await request, Is.EqualTo((HttpStatusCode.OK, body)));

    private static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named)
    {
        AssertError(answer, HttpStatusCode.BadRequest, "invalidRequest");
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{named}'"));
    }

    private static void AssertError((HttpStatusCode Status, string Body) answer, HttpStatusCode status, string kind)
    {
        Assert.That(answer.Status, Is.EqualTo(status), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo(kind));
    }
}
