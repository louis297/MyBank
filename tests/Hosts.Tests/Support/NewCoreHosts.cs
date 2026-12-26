using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>The two hosts of a test of the new core, and what the test asks at the operator listener of bank-api.</summary>
internal static class NewCoreHosts
{
    public const string Customers = "/operator/core/customers";
    public const string Accounts = "/operator/core/accounts";
    public const string Products = "/operator/core/products";

    /// <summary>A client of the operator listener of bank-api, with the credential of the operator ana.</summary>
    public static HttpClient Listener(int operatorPort) => OperatorListenerTests.Client(operatorPort, "ana0123456789abcdefghijklmnopqrstuvw");

    public static HostProcess StartApi(TestDatabase database, int operatorPort)
    {
        var variables = OperatorListenerTests.Variables(database, operatorPort);
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    /// <summary>bank-worker, which looks every second for a business date to close.</summary>
    public static HostProcess StartWorker(TestDatabase database)
    {
        var variables = Variables.Of(database);
        variables["Core__Eod__Interval"] = "00:00:01";
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    /// <summary>Sends a body to a route, and gives its answer.</summary>
    public static async Task<string> Ask(HttpClient listener, string path, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await listener.PostAsync(path, content);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Reads a route, which answers 200.</summary>
    public static async Task<string> Read(HttpClient listener, string path)
    {
        using var response = await listener.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    /// <summary>What a route gives, once it is as expected, or after so many seconds. The usual 30 are enough for the close of a few business dates.</summary>
    public static async Task<string> Once(HttpClient listener, string path, Func<string, bool> expected, int seconds = 30)
    {
        for (var n = 0; ; n++)
        {
            var body = await Read(listener, path);
            if (expected(body) || n == 5 * seconds)
            {
                return body;
            }

            await Task.Delay(200);
        }
    }

    /// <summary>The text of a field of an answer, or null when it has none.</summary>
    public static string? Text(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty(field, out var value) ? value.GetString() : null;
    }

    /// <summary>Starts the new core on a date in fast-forward, with NZD and USD, and in each with deposits, interest expense, interest payable and tax payable.</summary>
    public static async Task StartTheCore(HttpClient listener, string first = "2027-03-01")
    {
        await Ask(listener, "/operator/core/first-business-date", $$"""{ "firstBusinessDate": "{{first}}", "calendarMode": "fastForward" }""");
        foreach (var currency in new[] { "NZD", "USD" })
        {
            await Ask(listener, "/operator/core/ledger-currencies", $$"""{ "currency": "{{currency}}" }""");
            foreach (var (number, name, type, hasSubledger) in new[]
            {
                ("2010", "Customer deposits", "liability", "true"), ("5010", "Interest expense", "expense", "false"), ("2020", "Interest payable", "liability", "false"),
                ("2030", "Withholding tax payable", "liability", "false"),
            })
            {
                var opened = await Ask(
                    listener,
                    "/operator/core/gl-accounts",
                    $$"""{ "glAccountNumber": "{{number}}-{{currency}}", "name": "{{name}} ({{currency}})", "glAccountType": "{{type}}", "currency": "{{currency}}", "hasSubledger": {{hasSubledger}} }""");
                Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), $"{number}-{currency}");
            }
        }
    }

    /// <summary>
    /// Starts the new core, with a product that pays no interest in each currency, and opens two customers: the first with an account in NZD and one
    /// in USD, the second with one in NZD.
    /// </summary>
    public static async Task OpenTheFirst(HttpClient listener)
    {
        await StartTheCore(listener);
        foreach (var currency in new[] { "NZD", "USD" })
        {
            Assert.That(await Ask(listener, Products, Plain($"C{currency}", $"Corporate account ({currency})", currency)), Is.EqualTo("""{"outcome":"opened"}"""), currency);
        }

        foreach (var (path, body, answer) in new[]
        {
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Customers, """{ "requestId": "customer-2", "customerKind": "organisation", "name": "Kauri Timber Limited" }""", """{"outcome":"opened","customerNumber":"C100002"}"""),
            (Accounts, Account("account-1", "C100001", "CNZD"), Opened("99-0001-0500007-000")),
            (Accounts, Account("account-2", "C100001", "CUSD"), Opened("99-0001-0500015-000")),
            (Accounts, Account("account-3", "C100002", "CNZD"), Opened("99-0001-0500023-000")),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }
    }

    /// <summary>The request that opens a product that pays no interest, under the deposits of its currency.</summary>
    public static string Plain(string code, string name, string currency) =>
        $$"""{ "productCode": "{{code}}", "name": "{{name}}", "currency": "{{currency}}", "glAccountNumber": "2010-{{currency}}", "paysInterest": false }""";

    /// <summary>The request that opens a product that pays interest, under the deposits of its currency, with its interest expense, interest payable and tax payable.</summary>
    public static string Interest(string code, string name, string currency, params (string From, string Rate)[] tiers)
    {
        var written = tiers.Select(tier => $$"""{ "fromAmount": { "amount": "{{tier.From}}", "currency": "{{currency}}" }, "annualRate": "{{tier.Rate}}" }""");
        return $$"""
            { "productCode": "{{code}}", "name": "{{name}}", "currency": "{{currency}}", "glAccountNumber": "2010-{{currency}}", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-{{currency}}", "interestPayableGlAccountNumber": "2020-{{currency}}", "taxPayableGlAccountNumber": "2030-{{currency}}", "dayCount": "actual365", "tiers": [{{string.Join(", ", written)}}] }
            """;
    }

    /// <summary>The request that opens an account under a product.</summary>
    public static string Account(string requestId, string customer, string product) =>
        $$"""{ "requestId": "{{requestId}}", "customerNumber": "{{customer}}", "productCode": "{{product}}" }""";

    /// <summary>What an opening of an account answers.</summary>
    public static string Opened(string accountNumber) => $$"""{"outcome":"opened","accountNumber":"{{accountNumber}}"}""";
}
