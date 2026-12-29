using System.Net;
using System.Text.Json;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tests.Support;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R25: the two operator routes of the tax report, in the operator frame.</summary>
public sealed class TaxReportRouteTests : InterestFixture
{
    private const string Reports = "/operator/core/tax-reports";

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
    public async Task The_report_and_its_lines_are_read()
    {
        await Start();
        var aroha = await CustomerWith(Given("49091850", 17.5m), name: "Aroha Ngata");
        var kauri = await CustomerWith(Given("35901981", exempt: true), CustomerKind.Organisation, "Kauri Holdings");
        var (first, second) = (await AccountOf(aroha, 1940.71m), await AccountOf(kauri, 1940.71m));
        await CloseUpTo(Day(32));
        await StartTheProgram();

        const string December = "\"currency\":\"NZD\",\"firstDate\":\"2026-12-01\",\"lastDate\":\"2026-12-31\"";
        Assert.That(await Program.Get($"{Reports}/NZD/2026-12/2026-12"), Is.EqualTo((HttpStatusCode.OK,
            $$$"""{"outcome":"found",{{{December}}},"periodClosed":false,"interest":{"amount":"5.82","currency":"NZD"}""" +
            ""","taxWithheld":{"amount":"1.02","currency":"NZD"},"exemptInterest":{"amount":"5.82","currency":"NZD"},"interestPayments":2,"lines":2""" +
            $$$""","glAccounts":[{"glAccountNumber":"{{{TaxPayable}}}","taxCredits":{"amount":"1.02","currency":"NZD"},"taxDebits":{"amount":"0.00","currency":"NZD"}}]""" +
            ""","taxInGl":{"amount":"1.02","currency":"NZD"},"difference":{"amount":"0.00","currency":"NZD"},"tax":"agree"}""")));
        var ofTheFirst =
            $$$"""{"accountNumber":"{{{first}}}","customerNumber":"{{{aroha}}}","customerKind":"person","customerName":"Aroha Ngata","taxNumber":"49091850"}""".TrimEnd('}') +
            ""","interest":{"amount":"5.82","currency":"NZD"},"taxWithheld":{"amount":"1.02","currency":"NZD"},"exemptInterest":{"amount":"0.00","currency":"NZD"}""" +
            ""","interestPayments":1,"lastPaidDate":"2026-12-01","treatment":"chosenRate","rate":"17.5"}""";
        var ofTheSecond =
            $$$"""{"accountNumber":"{{{second}}}","customerNumber":"{{{kauri}}}","customerKind":"organisation","customerName":"Kauri Holdings","taxNumber":"35901981"}""".TrimEnd('}') +
            ""","interest":{"amount":"0.00","currency":"NZD"},"taxWithheld":{"amount":"0.00","currency":"NZD"},"exemptInterest":{"amount":"5.82","currency":"NZD"}""" +
            ""","interestPayments":1,"lastPaidDate":"2026-12-01","treatment":"exempt"}""";
        Assert.That(
            await Program.Get($"{Reports}/NZD/2026-12/2026-12/lines/0"),
            Is.EqualTo((HttpStatusCode.OK, $$$"""{"outcome":"found",{{{December}}},"lines":[{{{ofTheFirst}}},{{{ofTheSecond}}}],"more":false}""")));
        Assert.That(
            await Program.Get($"{Reports}/NZD/2026-12/2026-12/lines/{first}"),
            Is.EqualTo((HttpStatusCode.OK, $$$"""{"outcome":"found",{{{December}}},"lines":[{{{ofTheSecond}}}],"more":false}""")));
        Assert.That(
            await Program.Get($"{Reports}/NZD/2026-12/2026-12/lines/99-0001-0989981-001"), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownAccount"}""")));
    }

    [Test]
    public async Task A_customer_with_no_tax_number_has_none_in_its_line_and_a_difference_is_a_result()
    {
        await Start();
        await AccountOf(await CustomerWithNoTaxData(), 1940.71m);
        await CloseUpTo(Day(32));
        WroteWrongInterest = true;
        await AsTheOwner("UPDATE core.Withholding SET Amount = 2.60");
        await StartTheProgram();

        var (status, body) = await Program.Get($"{Reports}/NZD/2026-01/2026-12");
        var (_, lines) = await Program.Get($"{Reports}/NZD/2026-12/2026-12/lines/0");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        Assert.That(body, Does.EndWith(""","difference":{"amount":"-0.02","currency":"NZD"},"tax":"differ"}"""));
        Assert.That(lines, Does.Not.Contain("taxNumber").And.Contain(""","treatment":"noTaxNumber","rate":"45"}"""));
    }

    [Test]
    public async Task A_currency_that_the_core_keeps_no_books_in_is_unknown()
    {
        await Start();
        await StartTheProgram();

        foreach (var path in new[] { "JPY/2026-12/2026-12", "JPY/2026-12/2026-12/lines/0" })
        {
            Assert.That(await Program.Get($"{Reports}/{path}"), Is.EqualTo((HttpStatusCode.OK, """{"outcome":"unknownCurrency"}""")));
        }
    }

    [TestCase("XXX/2026-12/2026-12", "currency")]
    [TestCase("nzd/2026-12/2026-12", "currency")]
    [TestCase("NZD/2026-13/2026-12", "firstMonth")]
    [TestCase("NZD/2026-1/2026-12", "firstMonth")]
    [TestCase("NZD/2026-12-01/2026-12", "firstMonth")]
    [TestCase("NZD/2026-12/2027", "lastMonth")]
    [TestCase("NZD/2027-01/2026-12", "firstMonth")]
    [TestCase("NZD/2026-12/2027-12", "firstMonth")]
    [TestCase("NZD/2026-13/2026-12/lines/0", "firstMonth")]
    [TestCase("NZD/2026-12/2026-12/lines/00", "afterAccountNumber")]
    [TestCase("NZD/2026-12/2026-12/lines/100", "afterAccountNumber")]
    [TestCase("NZD/2026-12/2026-12/lines/99-0001-0500008-000", "afterAccountNumber")]
    public async Task A_path_outside_its_form_answers_400(string path, string value)
    {
        await Start();
        await StartTheProgram();

        var (status, body) = await Program.Get($"{Reports}/{path}");

        Assert.That(body, Is.Not.Empty, "an answer with no body is of no route");
        using var error = JsonDocument.Parse(body);
        Assert.That((status, error.RootElement.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")), body);
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{value}'"));
    }

    private async Task StartTheProgram() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);
}
