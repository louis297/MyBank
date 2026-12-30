using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG5 R14, R15: Fineract's report <c>Trial Balance Table</c>, the sixteen lines, the sums, and the running balances.</summary>
public sealed class ReportTrialBalanceTests : ReportFixture
{
    private const string TrialBalance =
        "GET /runreports/Trial%20Balance%20Table?R_officeId=1&R_startDate=2009-01-01&R_endDate=2026-11-10&genericResultSet=false";

    private decimal SumOf(string currency, string kind) =>
        ExpectedTransactions.Where(each => each.Currency == currency && each.Kind == kind).Sum(each => each.Amount);

    private async Task Refused(params string[] named)
    {
        var exit = await Report();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Output.ToString(), Is.Empty);
        foreach (var name in named)
        {
            Assert.That(Error.ToString(), Does.Contain(name));
        }
    }

    [Test]
    public async Task Each_gl_line_is_what_the_plans_and_the_tests_interest_give()
    {
        await Report();

        var expected = new List<string>();
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var settlement = SumOf(currency, "deposit") - SumOf(currency, "withdrawal");
            var interest = SumOf(currency, "interestPosting");
            var tax = SumOf(currency, "withholdTax");
            expected.AddRange(
            [
                $"gl 1010-{currency} debit {Amount(settlement)}",
                $"gl 1900-{currency} debit 0.00",
                $"gl 2010-{currency} credit {Amount(settlement + interest - tax)}",
                $"gl 2030-{currency} credit {Amount(tax)}",
                $"gl 2900-{currency} credit 0.00",
                $"gl 4900-{currency} credit 0.00",
                $"gl 5010-{currency} debit {Amount(interest)}",
                $"gl 5900-{currency} debit 0.00",
            ]);
        }

        Assert.That(LinesOf("gl"), Is.EqualTo(expected.Order(StringComparer.Ordinal)), Error.ToString());
    }

    [Test]
    public async Task The_trial_balance_lines_give_two_equal_sums_for_each_currency()
    {
        await Report();

        var lines = LinesOf("trial-balance").Select(line => line.Split(' ')).ToList();
        Assert.That(lines.Select(line => line[1]), Is.EqualTo(new[] { "NZD", "USD" }), Error.ToString());
        foreach (var line in lines)
        {
            Assert.That(line[2], Is.EqualTo(line[3]));
            Assert.That(line[2], Is.Not.EqualTo("0.00"));
        }
    }

    [Test]
    public async Task Fineracts_report_is_asked_for_the_office_1_from_2009_01_01_to_the_close_of_business_date()
    {
        await Report();

        Assert.That(Bank.Requests.Where(request => request.StartsWith("GET /runreports/", StringComparison.Ordinal)), Is.EqualTo(new[] { TrialBalance }), Error.ToString());
    }

    [Test]
    public async Task A_GL_account_with_no_row_has_zero_on_the_side_its_type_gives()
    {
        await Report();

        Assert.That(LinesOf("gl"), Is.SupersetOf(new[]
        {
            "gl 1900-NZD debit 0.00", "gl 5900-NZD debit 0.00", "gl 2900-NZD credit 0.00", "gl 4900-NZD credit 0.00",
        }), Error.ToString());
    }

    [Test]
    public async Task A_seventeenth_GL_account_is_refused()
    {
        var extra = JsonNode.Parse(Bank.GlAccounts[0]!.ToJsonString())!;
        extra["id"] = 99;
        extra["glCode"] = "1020-NZD";
        Bank.GlAccounts.Add(extra);

        await Refused("1020-NZD");
    }

    [Test]
    public async Task Fifteen_GL_accounts_are_refused_and_the_refusal_names_the_one_missing_and_load()
    {
        Bank.GlAccounts.Remove(Bank.GlAccounts.Single(account => (string?)account!["glCode"] == "4900-USD"));

        await Refused("4900-USD", "load");
    }

    [Test]
    public async Task A_row_that_names_a_glcode_the_chart_does_not_have_is_refused()
    {
        Bank.TamperTrialBalance = rows => rows.Add(new JsonObject { ["glcode"] = "3010-NZD", ["name"] = "Equity", ["debit"] = null, ["credit"] = 1.0m });

        await Refused("3010-NZD");
    }

    [Test]
    public async Task A_row_with_both_figures_is_refused()
    {
        Bank.TamperTrialBalance = rows => rows[0]!["credit"] = 1.0m;

        await Refused("1010-NZD", "both");
    }

    [Test]
    public async Task A_row_with_neither_figure_is_refused()
    {
        Bank.TamperTrialBalance = rows => rows[0]!["debit"] = null;

        await Refused("1010-NZD", "neither");
    }

    [Test]
    public async Task The_latest_journal_entry_by_date_is_asked_for_each_of_the_sixteen_GL_accounts_in_the_order_of_the_chart()
    {
        await Report();

        var ids = Bank.GlAccounts.ToDictionary(account => (string)account!["glCode"]!, account => (long)account!["id"]!);
        Assert.That(
            Bank.Requests.Where(request => request.StartsWith("GET /journalentries?glAccountId=", StringComparison.Ordinal)),
            Is.EqualTo(ReferenceData.GlAccounts.SelectMany(account => LatestReads(ids[account.Code], account.Code))),
            Error.ToString());
        Assert.That(Bank.Entries.Select(entry => entry.GlCode), Has.None.EqualTo("1900-NZD"), "a GL account with no entry is asked for once");
    }
}
