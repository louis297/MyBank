using System.Text;
using System.Text.Json.Nodes;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R22 and R23: which figures of a control report a batch takes, and the bank's words for them.</summary>
public sealed class ControlTotalsTests
{
    [Test]
    public void The_small_report_gives_each_control_total_with_the_figure_of_its_line()
    {
        var totals = Totals(WrittenReport.Small());

        Assert.That(totals.ToJsonString(), Is.EqualTo(string.Concat(
            "{",
            $"\"customers\":{{\"count\":3,\"sha256\":\"{WrittenReport.CustomerNumbers}\"}},",
            "\"taxNumbersHeld\":3,",
            $"\"accounts\":{{\"count\":4,\"sha256\":\"{WrittenReport.AccountNumbers}\"}},",
            "\"accountsInUse\":[{\"productCode\":\"SNZD\",\"currency\":\"NZD\",\"count\":3},{\"productCode\":\"SUSD\",\"currency\":\"USD\",\"count\":1}],",
            "\"blocks\":[],",
            "\"balances\":[{\"currency\":\"NZD\",\"accounts\":3,\"amount\":\"2051.69\"},{\"currency\":\"USD\",\"accounts\":1,\"amount\":\"500.00\"}],",
            "\"onHold\":[{\"currency\":\"NZD\",\"accounts\":1,\"amount\":\"25.00\"},{\"currency\":\"USD\",\"accounts\":0,\"amount\":\"0.00\"}],",
            "\"interestNotPosted\":[{\"currency\":\"NZD\",\"amount\":\"0.00\"},{\"currency\":\"USD\",\"amount\":\"0.00\"}],",
            "\"glBalances\":[",
            "{\"glAccountNumber\":\"1010-NZD\",\"side\":\"debit\",\"amount\":\"2049.50\"},{\"glAccountNumber\":\"1010-USD\",\"side\":\"debit\",\"amount\":\"500.00\"},",
            "{\"glAccountNumber\":\"2010-NZD\",\"side\":\"credit\",\"amount\":\"2051.69\"},{\"glAccountNumber\":\"2010-USD\",\"side\":\"credit\",\"amount\":\"500.00\"},",
            "{\"glAccountNumber\":\"2030-NZD\",\"side\":\"credit\",\"amount\":\"0.47\"},{\"glAccountNumber\":\"2030-USD\",\"side\":\"credit\",\"amount\":\"0.00\"},",
            "{\"glAccountNumber\":\"5010-NZD\",\"side\":\"debit\",\"amount\":\"2.66\"},{\"glAccountNumber\":\"5010-USD\",\"side\":\"debit\",\"amount\":\"0.00\"}],",
            "\"trialBalance\":[{\"currency\":\"NZD\",\"debits\":\"2052.16\",\"credits\":\"2052.16\"},{\"currency\":\"USD\",\"debits\":\"500.00\",\"credits\":\"500.00\"}]",
            "}")));
    }

    [Test]
    public void The_accounts_in_use_are_the_active_ones_and_every_account_is_counted_among_the_numbers()
    {
        var report = WrittenReport.Small();
        report.Accounts["SNZD NZD active"] = 349;
        report.Accounts["SNZD NZD closed"] = 34;
        report.Accounts["SNZD NZD submitted.and.pending.approval"] = 2;

        var totals = Totals(report);

        Assert.That(totals["accountsInUse"]!.ToJsonString(), Is.EqualTo("""[{"productCode":"SNZD","currency":"NZD","count":349},{"productCode":"SUSD","currency":"USD","count":1}]"""));
        Assert.That((int?)totals["accounts"]!["count"], Is.EqualTo(386));
        Assert.That((int?)totals["balances"]![0]!["accounts"], Is.EqualTo(385));
    }

    [Test]
    public void A_corporate_product_keeps_its_code()
    {
        var report = WrittenReport.Small();
        report.Accounts["CNZD NZD active"] = 3;
        report.Accounts["CUSD USD active"] = 2;

        Assert.That(Totals(report)["accountsInUse"]!.AsArray().Select(line => (string?)line!["productCode"]), Is.EqualTo(new[] { "CNZD", "CUSD", "SNZD", "SUSD" }));
    }

    [Test]
    public void A_block_is_said_by_what_it_blocks_in_the_order_of_the_lines()
    {
        var report = WrittenReport.Small();
        (report.Blocked["block"], report.Blocked["blockCredit"], report.Blocked["blockDebit"]) = (2, 6, 5);

        Assert.That(Totals(report)["blocks"]!.ToJsonString(), Is.EqualTo("""[{"blocks":"allActivity","count":2},{"blocks":"credits","count":6},{"blocks":"debits","count":5}]"""));
    }

    [Test]
    public void An_amount_keeps_the_digits_of_the_report()
    {
        var report = WrittenReport.Small();
        report.Balances["NZD"] = 3942377.215m;
        report.Movements["NZD"] = 2051.69m;

        Assert.That((string?)Totals(report)["balances"]![0]!["amount"], Is.EqualTo("3942377.215"));
    }

    [Test]
    public void An_account_in_use_on_a_product_that_the_mapping_does_not_have_refuses_the_report()
    {
        var report = WrittenReport.Small();
        report.Accounts["XNZD NZD active"] = 1;

        IsRefused(report, "accounts XNZD NZD active 1");
    }

    [Test]
    public void An_account_in_another_state_on_such_a_product_does_not()
    {
        var report = WrittenReport.Small();
        report.Accounts["XNZD NZD closed"] = 1;

        Assert.That((int?)Totals(report)["accounts"]!["count"], Is.EqualTo(5));
    }

    [Test]
    public void A_sub_status_that_the_mapping_does_not_have_refuses_the_report()
    {
        var report = WrittenReport.Small();
        report.Blocked["dormant"] = 1;

        IsRefused(report, "blocked dormant 1");
    }

    [Test]
    public void A_figure_of_a_GL_account_that_becomes_none_refuses_the_report()
    {
        var report = WrittenReport.Small();
        (report.Gl["1900-NZD"], report.Gl["2900-NZD"]) = (5m, 5m);

        IsRefused(report, "gl 1900-NZD debit 5.00");
    }

    private static JsonObject Totals(WrittenReport report) => JsonNode.Parse(ControlTotals.Of(Read(report)).ToString())!.AsObject();

    private static ControlReport Read(WrittenReport report) => ControlReport.Read(Encoding.UTF8.GetBytes(report.Text), new DateOnly(2026, 12, 5));

    /// <summary>The report agrees with itself, and the mapping has no row for one line of it.</summary>
    private static void IsRefused(WrittenReport report, string line)
    {
        var read = Read(report);

        Assert.That(() => ControlTotals.Of(read), Throws.TypeOf<ControlReportRefused>().With.Message.Contains($"line {report.NumberOf(line)}:"));
    }
}
