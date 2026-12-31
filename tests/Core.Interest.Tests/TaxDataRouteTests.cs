using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R25: the two operator routes of tax data, in the operator frame. Ana is the operator.</summary>
public sealed class TaxDataRouteTests : InterestFixture
{
    private const string Aroha = "49091850";

    private OperatorRouteProgram? _program;

    private OperatorRouteProgram Program => _program ?? throw new InvalidOperationException("The test started no program.");

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
            _program = null;
        }
    }

    [Test]
    public async Task Tax_data_is_set_and_then_already_set_and_is_read_with_how_long_each_record_holds()
    {
        var customer = await ACustomerAndTheProgram();
        var body = Asking();

        Assert.That(await Program.Post(Of(customer), body.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"set","taxDataNumber":1}""")));
        Assert.That(await Program.Post(Of(customer), body.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"alreadySet","taxDataNumber":1}""")));
        foreach (var rate in new[] { "33", "30" })
        {
            var later = Asking();
            (later["holdsFromDate"], later["chosenRate"]) = ("2026-11-05", rate);
            Assert.That((await Program.Post(Of(customer), later.ToJsonString())).Body, Does.Contain("\"set\""));
        }

        var nothing = Asking();
        nothing["holdsFromDate"] = "2026-11-09";
        nothing.Remove("taxNumber");
        nothing.Remove("chosenRate");
        Assert.That(await Program.Post(Of(customer), nothing.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"set","taxDataNumber":4}""")));

        const string Set = "\"setOnDate\":\"2026-11-01\",\"setBy\":\"ana\",\"setDateTime\":\"2026-11-01T02:00:00Z\"";
        Assert.That(await Program.Get(Of(customer)), Is.EqualTo((HttpStatusCode.OK,
            $$$"""{"outcome":"found","customerNumber":"{{{customer}}}","customerKind":"person","taxRule":"nzRwt","taxData":[""" +
            $$$"""{"taxDataNumber":1,"holdsFromDate":"2026-11-01","holdsToDate":"2026-11-04","taxNumber":"49091850","chosenRate":"17.5","exempt":false,{{{Set}}}},""" +
            $$$"""{"taxDataNumber":2,"holdsFromDate":"2026-11-05","replacedBy":3,"taxNumber":"49091850","chosenRate":"33","exempt":false,{{{Set}}}},""" +
            $$$"""{"taxDataNumber":3,"holdsFromDate":"2026-11-05","holdsToDate":"2026-11-08","taxNumber":"49091850","chosenRate":"30","exempt":false,{{{Set}}}},""" +
            $$$"""{"taxDataNumber":4,"holdsFromDate":"2026-11-09","exempt":false,{{{Set}}}}],"holdsNow":1,"treatment":"chosenRate","rate":"17.5"}""")));
    }

    [Test]
    public void The_request_id_of_the_tax_data_that_a_taking_on_brings_has_the_customer_number()
    {
        Assert.That(() => TaxDataRequestId.OfATakingOn(CustomerNumber.Of("C000123")).Value, Is.EqualTo("TKO-T-C000123"));
        Assert.That(() => TaxDataRequestId.OfATakingOn(CustomerNumber.Of("C000123")).IsOfATakingOn, Is.True);
        Assert.That(() => new[] { "TKO", "tko-1", "XTKO-1" }.Where(text => TaxDataRequestId.Of(text).IsOfATakingOn), Is.Empty);
    }

    /// <summary>MG5 R16: were an operator to use one first, a load could not set what it is for.</summary>
    [Test]
    public async Task A_request_id_of_a_taking_on_is_no_operators_to_give()
    {
        var customer = await ACustomerAndTheProgram();
        var body = Asking();
        foreach (var request in new[] { "TKO-T-C000123", "TKO-1" })
        {
            body["requestId"] = request;
            var (status, answer) = await Program.Post(Of(customer), body.ToJsonString());
            Assert.That((status, Kind(answer)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), request);
            Assert.That(answer, Does.Contain("requestId").And.Contain("TKO-"));
        }

        Assert.That((await Program.Get(Of(customer))).Body, Does.Contain("\"taxData\":[]"), "nothing is written");
        foreach (var request in new[] { "TKO", "XTKO-1" })
        {
            body["requestId"] = request;
            Assert.That((await Program.Post(Of(customer), body.ToJsonString())).Body, Does.Contain("\"set\""), request);
        }
    }

    [Test]
    public async Task The_tax_data_of_a_customer_who_has_none_and_of_one_who_is_exempt()
    {
        var customer = await ACustomerAndTheProgram();

        Assert.That(await Program.Get(Of(customer)), Is.EqualTo((HttpStatusCode.OK,
            $$"""{"outcome":"found","customerNumber":"{{customer}}","customerKind":"person","taxRule":"nzRwt","taxData":[],"treatment":"noTaxNumber","rate":"45"}""")));

        await SetTaxData(customer, First, Given(Aroha, exempt: true));

        var (_, body) = await Program.Get(Of(customer));
        Assert.That(body, Does.EndWith("""],"holdsNow":1,"treatment":"exempt"}"""));
        Assert.That(await Program.Get(Of(CustomerNumber.Of("C999999"))), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCustomer"}""")));
    }

    [Test]
    public async Task Tax_data_that_is_not_set_says_why()
    {
        var customer = await ACustomerAndTheProgram();
        var body = Asking();

        Assert.That(
            await Program.Post(Of(CustomerNumber.Of("C999999")), body.ToJsonString()), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"unknownCustomer"}""")));
        body["holdsFromDate"] = "2026-10-31";
        Assert.That(
            await Program.Post(Of(customer), body.ToJsonString()),
            Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"beforeBusinessDate","businessDate":"2026-11-01"}""")));
        (body["holdsFromDate"], body["chosenRate"]) = ("2026-11-01", "28");
        Assert.That(
            await Program.Post(Of(customer), body.ToJsonString()),
            Is.EqualTo((HttpStatusCode.OK, """{"outcome":"refused","reason":"taxDataNotAllowed","ruleReason":"rateNotOffered"}""")));

        body["chosenRate"] = "33";
        Assert.That((await Program.Post(Of(customer), body.ToJsonString())).Status, Is.EqualTo(HttpStatusCode.OK));
        body["chosenRate"] = "30";
        var (status, answer) = await Program.Post(Of(customer), body.ToJsonString());
        Assert.That((status, Kind(answer)), Is.EqualTo((HttpStatusCode.Conflict, "requestIdReused")));

        await StartTheClose(First);
        (status, answer) = await Program.Post(Of(customer), Asking().ToJsonString());
        Assert.That((status, Kind(answer)), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")));
    }

    [TestCase("requestId", null)]
    [TestCase("requestId", "\"tax 1\"")]
    [TestCase("holdsFromDate", null)]
    [TestCase("holdsFromDate", "\"2026-11-31\"")]
    [TestCase("holdsFromDate", "\"1 November\"")]
    [TestCase("taxNumber", "\"136410133\"")]
    [TestCase("taxNumber", "\"49-091-850\"")]
    [TestCase("taxNumber", "\"\"")]
    [TestCase("chosenRate", "\"17.255\"")]
    [TestCase("chosenRate", "\"17,5\"")]
    [TestCase("chosenRate", "17.5")]
    [TestCase("exempt", null)]
    [TestCase("exempt", "\"no\"")]
    [TestCase("treatment", "\"exempt\"")]
    public async Task A_request_to_set_tax_data_outside_its_form_answers_400(string field, string? value)
    {
        var customer = await ACustomerAndTheProgram();
        var body = Asking();
        body.Remove(field);
        if (value is not null)
        {
            body[field] = JsonNode.Parse(value);
        }

        var answer = await Program.Post(Of(customer), body.ToJsonString());

        Assert.That((answer.Status, Kind(answer.Body)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), answer.Body);
        Assert.That(Detail(answer.Body), Does.Contain($"'{field}'"));
        if (field == "taxNumber" && value is { Length: > 2 })
        {
            Assert.That(answer.Body, Does.Not.Contain(value.Trim('"')), "a tax number is personal data");
        }

        Assert.That((await TaxDataOf(customer))!.Records, Is.Empty);
    }

    [TestCase("C10001")]
    [TestCase("X100001")]
    public async Task A_customer_number_outside_its_form_answers_400(string number)
    {
        await ACustomerAndTheProgram();
        var path = $"/operator/core/customers/{number}/tax-data";

        foreach (var answer in new[] { await Program.Get(path), await Program.Post(path, Asking().ToJsonString()) })
        {
            Assert.That((answer.Status, Kind(answer.Body)), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), answer.Body);
            Assert.That(Detail(answer.Body), Does.Contain("'customerNumber'"));
        }
    }

    /// <summary>R24: of a request that sets tax data, of one that the tax rule refuses, of one that uses a request id again, and of one with a tax number that is none.</summary>
    [Test]
    public async Task No_log_entry_and_no_trace_holds_a_tax_number()
    {
        const string NoNumber = "136410133";
        using var logs = new ListLoggerProvider();
        var customer = await ACustomerAndTheProgram(logs);
        var (set, refused, again, outside) = (Asking(), Asking(), Asking(), Asking());
        refused["chosenRate"] = "28";
        (again["requestId"], again["chosenRate"]) = (set["requestId"]!.DeepClone(), "33");
        outside["taxNumber"] = NoNumber;

        var traced = await OwnTrace.Of(async () =>
        {
            foreach (var (body, status) in new[]
            {
                (set, HttpStatusCode.OK), (refused, HttpStatusCode.OK), (again, HttpStatusCode.Conflict), (outside, HttpStatusCode.BadRequest),
            })
            {
                var answer = await Program.Post(Of(customer), body.ToJsonString());
                Assert.That(answer.Status, Is.EqualTo(status), answer.Body);
            }

            Assert.That((await Program.Get(Of(customer))).Body, Does.Contain(Aroha), "the read gives the tax number that was set");
            await EndTheProgram();
        });

        var logged = logs.Entries.Select(entry => entry.Message).ToList();
        Assert.That(logged, Has.Some.Contains($"Set the tax data of the customer {customer}").And.Some.Contains("tax-data"), "the use case and the operator frame log");
        Assert.That(traced, Has.Some.Contains("tax-data"), "the requests are traced");
        foreach (var number in new[] { Aroha, NoNumber })
        {
            Assert.That(logged.Concat(traced), Has.None.Contains(number), number);
        }
    }

    private static string Of(CustomerNumber customer) => $"/operator/core/customers/{customer}/tax-data";

    private static JsonObject Asking() => new()
    {
        ["requestId"] = AccountsFixtures.RequestId().Value, ["holdsFromDate"] = "2026-11-01", ["taxNumber"] = Aroha, ["chosenRate"] = "17.5", ["exempt"] = false,
    };

    private static string? Kind(string body) => Member(body, "kind");

    private static string? Detail(string body) => Member(body, "detail");

    private static string? Member(string body, string name)
    {
        Assert.That(body, Is.Not.Empty, "an answer with no body is of no route");
        using var error = JsonDocument.Parse(body);
        return error.RootElement.TryGetProperty(name, out var its) ? its.GetString() : null;
    }

    private async Task<CustomerNumber> ACustomerAndTheProgram(ListLoggerProvider? logs = null)
    {
        await Start();
        var customer = await CustomerWithNoTaxData();
        _program = await OperatorRouteProgram.Start(Database.Core, Clock, logs);
        return customer;
    }
}
