using System.Text.Json;
using System.Text.Json.Nodes;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG7 R11 and R12: the first business date, the chart and the products of a mock run, by the requests of an operator.</summary>
public sealed class MockRunReferenceDataTests : MockRunFixture
{
    private const string Operator = "http://127.0.0.1:14412/operator/core/";

    private IReadOnlyList<Call> Sent => [.. Tools.Calls.Where(call => call.Method == "POST")];

    [Test]
    public async Task The_first_business_date_comes_first_then_each_currency_with_its_chart_and_then_the_products()
    {
        await Make("2026-12-05", StandInTools.MigrationBank);

        Assert.That(Sent.Select(Short), Is.EqualTo(new[]
        {
            "first-business-date 2026-12-06 fastForward",
            "ledger-currencies NZD",
            "gl-accounts 1010-NZD", "gl-accounts 2010-NZD", "gl-accounts 2020-NZD", "gl-accounts 2030-NZD", "gl-accounts 2040-NZD", "gl-accounts 5010-NZD", "gl-accounts 1090-NZD",
            "ledger-currencies USD",
            "gl-accounts 1010-USD", "gl-accounts 2010-USD", "gl-accounts 2020-USD", "gl-accounts 2030-USD", "gl-accounts 2040-USD", "gl-accounts 5010-USD", "gl-accounts 1090-USD",
            "products CNZD", "products CUSD", "products SNZD", "products SNZD-OLD", "products SUSD",
        }));
        Assert.That(Sent.Select(call => call.Url), Is.All.StartsWith(Operator));
        Assert.That(Sent.Select(call => call.Credential), Is.All.EqualTo($"Authorization: Bearer {Tools.Secrets["operator-credential-local"]}"));
    }

    /// <summary>
    /// The stand-in of curl answers whatever it is asked. So the requests lie in a file, letter for letter, and Hosts.Tests sends that file to the real routes: a request
    /// that changes on one side alone fails here or there.
    /// </summary>
    [Test]
    public async Task The_requests_are_those_that_the_tests_of_the_hosts_send_to_the_routes()
    {
        await Make("2026-12-05", StandInTools.MigrationBank);

        Assert.That(
            Sent.Select(call => $"{call.Key} {call.Body}"),
            Is.EqualTo(await File.ReadAllLinesAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "OperatorRequests", "of-a-mock-run.txt"))));
    }

    [Test]
    public async Task Each_GL_account_is_that_of_the_mapping([Values("NZD", "USD")] string currency)
    {
        await Make("2026-12-05", StandInTools.MigrationBank);

        var opened = Sent.Where(call => call.Key == "gl-accounts").Select(call => JsonNode.Parse(call.Body)!).Where(body => (string?)body["currency"] == currency);
        Assert.That(opened.Select(body => $"{body["glAccountNumber"]}, {body["name"]}, {body["glAccountType"]}, {body["hasSubledger"]!.ToJsonString()}"), Is.EqualTo(new[]
        {
            $"1010-{currency}, Settlement ({currency}), asset, false",
            $"2010-{currency}, Customer deposits ({currency}), liability, true",
            $"2020-{currency}, Interest payable ({currency}), liability, false",
            $"2030-{currency}, Withholding tax payable ({currency}), liability, false",
            $"2040-{currency}, Balances of closed accounts ({currency}), liability, false",
            $"5010-{currency}, Interest expense ({currency}), expense, false",
            $"1090-{currency}, Migration transit ({currency}), asset, false",
        }));
    }

    [TestCase("CNZD", "NZD", "Corporate account (NZD)", "1.825", null)]
    [TestCase("CUSD", "USD", "Corporate account (USD)", "0.73", null)]
    [TestCase("SNZD", "NZD", "Savings account (NZD)", "4.38", 365)]
    [TestCase("SNZD-OLD", "NZD", "Savings account (NZD), earlier rate", "3.65", 365)]
    [TestCase("SUSD", "USD", "Savings account (USD)", "1.825", 365)]
    public async Task Each_product_is_that_of_the_mapping_at_the_rate_of_the_package(string code, string currency, string name, string rate, int? dormancy)
    {
        await Make("2026-12-05", StandInTools.MigrationBank);

        var expected = new JsonObject
        {
            ["productCode"] = code,
            ["name"] = name,
            ["currency"] = currency,
            ["glAccountNumber"] = $"2010-{currency}",
            ["paysInterest"] = true,
            ["interestExpenseGlAccountNumber"] = $"5010-{currency}",
            ["interestPayableGlAccountNumber"] = $"2020-{currency}",
            ["taxPayableGlAccountNumber"] = $"2030-{currency}",
            ["dayCount"] = "actual365",
            ["tiers"] = new JsonArray(new JsonObject { ["fromAmount"] = new JsonObject { ["amount"] = "0.00", ["currency"] = currency }, ["annualRate"] = rate }),
        };
        if (dormancy is { } days)
        {
            expected["dormancyPeriodDays"] = days;
        }

        var sent = Product(code);
        Assert.That(JsonNode.DeepEquals(sent, expected), Is.True, sent.ToJsonString());
    }

    [Test]
    public async Task No_product_is_made_that_the_package_does_not_name()
    {
        await Make("2026-12-05", [Line("CNZD", "NZD", null), Line("CUSD", "USD", null), Line("SNZD", "NZD", "3.65"), Line("SUSD", "USD", "1.825")]);

        Assert.That(Products().Select(product => (string?)product["productCode"]), Is.EqualTo(new[] { "CNZD", "CUSD", "SNZD", "SUSD" }));
        Assert.That(RateOf("SNZD"), Is.EqualTo("3.65"));
    }

    [TestCase("2026-12-31", "2027-01-01")]
    [TestCase("2028-02-28", "2028-02-29")]
    [TestCase("2027-02-28", "2027-03-01")]
    public async Task The_first_business_date_is_the_day_after_the_day_of_the_package(string asAt, string first)
    {
        await Make(asAt, StandInTools.MigrationBank);

        Assert.That(Sent.Take(1).Select(Short), Is.EqualTo(new[] { $"first-business-date {first} fastForward" }));
    }

    [Test]
    public async Task A_rate_is_sent_digit_for_digit()
    {
        await Make("2026-12-05", [Line("SUSD", "USD", "1.8250"), Line("CUSD", "USD", "0.10")]);

        Assert.That((RateOf("SUSD"), RateOf("CUSD")), Is.EqualTo(("1.8250", "0.10")), "a corporate product too takes the rate of its line, when that has one");
    }

    [Test]
    public async Task A_core_that_has_it_all_already_lets_the_part_go_on()
    {
        Tools.On("first-business-date", """answer='{"outcome":"alreadySet"}'""");
        Tools.On("ledger-currencies", """answer='{"outcome":"alreadyKept"}'""");
        Tools.On("gl-accounts", """answer='{"outcome":"alreadyOpen"}'""");
        Tools.On("products", """answer='{"outcome":"alreadyOpen"}'""");

        var said = await Make("2026-12-05", StandInTools.MigrationBank);

        Assert.That(said.OutputLines, Has.One.Matches("^part reference-data 0 [0-9]+$"), said.Error);
        Assert.That(Sent, Has.Count.EqualTo(22));
    }

    [TestCase("first-business-date", "", "answer='{\"outcome\":\"setOtherwise\",\"firstBusinessDate\":\"2026-11-01\"}'", "{\"outcome\":\"setOtherwise\",\"firstBusinessDate\":\"2026-11-01\"}")]
    [TestCase("ledger-currencies", "USD", "code=503 answer='{\"error\":\"unavailable\"}'", "503: {\"error\":\"unavailable\"}")]
    [TestCase("gl-accounts", "5010-NZD", "answer='{\"outcome\":\"openOtherwise\"}'", "{\"outcome\":\"openOtherwise\"}")]
    [TestCase("gl-accounts", "2040-USD", "code=401 answer=''", "401")]
    [TestCase("products", "SNZD-OLD", "answer='{\"outcome\":\"refused\",\"reason\":\"unknownGlAccount\"}'", "{\"outcome\":\"refused\",\"reason\":\"unknownGlAccount\"}")]
    [TestCase("products", "CNZD", "code=400 answer='{\"outcome\":\"opened\"}'", "400: {\"outcome\":\"opened\"}")]
    [TestCase("products", "CNZD", "code=000", "000")]
    [TestCase("products", "CNZD", "answer='no JSON'", "no JSON")]
    [TestCase("products", "CNZD", "answer='{\"outcome\":\"set\"}'", "{\"outcome\":\"set\"}")]
    public async Task An_answer_that_is_not_what_was_asked_for_stops_the_run(string key, string of, string does, string told)
    {
        Tools.On(key, $"if [[ \"$body\" == *'\"{of}'* ]]; then {does}; fi");

        var said = await Make("2026-12-05", StandInTools.MigrationBank);

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^2], Does.Match("^part reference-data 1 [0-9]+$"));
        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped reference-data [0-9]+$"));
        Assert.That(said.Error, Does.Contain($"/operator/core/{key}").And.Contain(told));
        Assert.That(Tools.Keys[^1], Is.EqualTo(key));
        Assert.That(Sent[^1].Body, Does.Contain(of), "no later request is sent, and nothing is loaded");
    }

    [TestCase("TNZD", "NZD", "1.5", "TNZD")]
    [TestCase("SUSD", "NZD", "1.825", "SUSD")]
    [TestCase("SNZD", "NZD", null, "SNZD")]
    public async Task A_product_that_the_mapping_does_not_have_so_stops_the_run_before_a_product_is_sent(string code, string currency, string? rate, string named)
    {
        var said = await Make("2026-12-05", [Line("CNZD", "NZD", null), Line(code, currency, rate)]);

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped reference-data [0-9]+$"));
        Assert.That(said.Error, Does.Contain(named));
        Assert.That(Sent.Select(call => call.Key), Has.No.Member("products"));
        Assert.That(Tools.Keys, Has.No.Member("load"));
    }

    [TestCase("control.json", "{}")]
    [TestCase("control.json", "no JSON")]
    [TestCase("products.jsonl", "no JSON")]
    public async Task A_package_that_cannot_be_read_stops_the_run(string file, string text)
    {
        Holds("package");
        await File.WriteAllTextAsync(Path.Combine(Folder, "package", file), text);

        var said = await Run("from=reference-data");

        Assert.That(said.Exit, Is.EqualTo(1));
        Assert.That(said.OutputLines[^1], Does.Match("^mock-run stopped reference-data [0-9]+$"));
        Assert.That(Sent, Is.Empty);
    }

    [Test]
    public async Task No_secret_is_in_an_argument_of_a_command()
    {
        await Run();

        Assert.That(Sent, Is.Not.Empty);
        foreach (var secret in Tools.Secrets.Values.Append(StoredPassword))
        {
            Assert.That(Tools.Calls.SelectMany(call => call.Arguments), Has.None.Contains(secret));
        }
    }

    private async Task<Said> Make(string asAt, IEnumerable<string> products)
    {
        Tools.Packages(asAt, products);
        Holds("package");
        return await Run("from=reference-data");
    }

    private static string Line(string code, string currency, string? rate) =>
        JsonSerializer.Serialize(new { productCode = code, currency, rate });

    private IEnumerable<JsonNode> Products() => Sent.Where(call => call.Key == "products").Select(call => JsonNode.Parse(call.Body)!);

    private JsonNode Product(string code)
    {
        var sent = Products().Where(product => (string?)product["productCode"] == code).ToList();
        Assert.That(sent, Has.Count.EqualTo(1), $"requests that open {code}");
        return sent[0];
    }

    private string? RateOf(string code) => (string?)Product(code)["tiers"]![0]!["annualRate"];

    /// <summary>A request in short: the last part of its path, and what it names.</summary>
    private static string Short(Call call)
    {
        var body = JsonNode.Parse(call.Body)!;
        var names = call.Key switch
        {
            "first-business-date" => $"{body["firstBusinessDate"]} {body["calendarMode"]}",
            "ledger-currencies" => $"{body["currency"]}",
            "gl-accounts" => $"{body["glAccountNumber"]}",
            _ => $"{body["productCode"]}",
        };
        return $"{call.Key} {names}";
    }
}
