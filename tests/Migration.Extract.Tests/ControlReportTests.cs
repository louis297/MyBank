using System.Text;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R18 to R21: a control report as the legacy side reads it, given its text and the date of the extract.</summary>
public sealed class ControlReportTests
{
    private static readonly DateOnly D = new(2026, 12, 5);

    [Test]
    public void The_small_report_is_read_line_for_line()
    {
        var small = WrittenReport.Small();

        var report = Read(small.Text);

        Assert.That(report.AsAt, Is.EqualTo(D));
        Assert.That(report.Lines.Select(line => line.Number), Is.EqualTo(Enumerable.Range(1, 57)));
        Assert.That(report.Of("balances").Select(line => (line.Fields[0], line.Count(1), line.Amount(2))), Is.EqualTo(new[] { ("NZD", 3, 2051.69m), ("USD", 1, 500m) }));
        Assert.That(report.Of("blocked"), Is.Empty);
    }

    /// <summary>MG6 R34: a report with no customer has 37 lines.</summary>
    [Test]
    public void The_report_of_an_empty_bank_is_read()
    {
        var report = Read(new WrittenReport().Text);

        Assert.That(report.Lines, Has.Count.EqualTo(37));
    }

    [TestCase("control-report 2", "control-report 1")]
    [TestCase("control-report 2", "control-report 2 2")]
    [TestCase("as-at 2026-12-05", "as-at 05/12/2026")]
    [TestCase("tax-numbers 3", "colour blue")]
    [TestCase("tax-numbers 3", "tax-numbers 3", "colour blue")]
    [TestCase("balances NZD 3 2051.69", "balances NZD 3")]
    [TestCase("balances NZD 3 2051.69", "balances NZD 3 2051.69 0.00")]
    [TestCase("balances NZD 3 2051.69", "balances NZD  2051.69")]
    [TestCase("balances NZD 3 2051.69", "balances AUD 3 2051.69")]
    [TestCase("balances USD 1 500.00")]
    [TestCase("customers entity active 1", "customers entity active 1.5")]
    [TestCase("customers entity active 1", "customers entity active -1")]
    [TestCase("customers entity active 1", "customers entity active 01")]
    [TestCase("customers entity active 1", "customers entity active 0")]
    [TestCase("customers entity active 1", "customers  active 1")]
    [TestCase("customer-numbers 3 " + WrittenReport.CustomerNumbers, "customer-numbers 3 683F6CCA")]
    [TestCase("accounts SUSD USD active 1", "accounts SUSD AUD active 1")]
    [TestCase("transactions 2026-11-02 deposit 1", "transactions 2026-13-02 deposit 1")]
    [TestCase("sum USD deposit 1 500.00", "sum USD deposit 1 5,00.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 1,000.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 500")]
    [TestCase("balances USD 1 500.00", "balances USD 1 500.0")]
    [TestCase("balances USD 1 500.00", "balances USD 1 500.000")]
    [TestCase("balances USD 1 500.00", "balances USD 1 0500.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 +500.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 -0.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 500.0000001")]
    [TestCase("interest-as-at USD none 1 0.00", "interest-as-at USD never 1 0.00")]
    [TestCase("gl 1900-NZD debit 0.00", "gl 1900-NZD left 0.00")]
    [TestCase("gl 1900-NZD debit 0.00")]
    [TestCase("gl 5900-USD debit 0.00", "gl 3010-NZD credit 0.00")]
    [TestCase("gl 5900-USD debit 0.00", "gl 5900-USD debit 0.00", "gl 5900-USD debit 1.00")]
    [TestCase("tax-numbers 3")]
    [TestCase("check USD trial-balance agrees")]
    [TestCase("check USD movements agrees", "check USD movements agree")]
    [TestCase("check USD movements agrees", "check USD movements differs")]
    [TestCase("check USD movements agrees", "check USD movements differs 1.00")]
    [TestCase("check USD movements agrees", "check USD movements agrees 1.00 1.00")]
    [TestCase("check USD running-balances agrees", "check USD running-balances differs")]
    [TestCase("check USD running-balances agrees", "check USD running-balances differs 3010-USD")]
    [TestCase("check USD movements agrees", "check USD colours agrees")]
    public void A_line_that_is_not_of_the_form_is_refused_by_its_number(string line, params string[] instead)
    {
        var number = WrittenReport.Small().NumberOf(line) + Math.Max(0, instead.Length - 1);

        IsRefused(WrittenReport.Small().With(line, instead).Text, $"line {number}:");
    }

    [Test]
    public void The_kinds_come_in_their_order_and_the_lines_of_a_kind_in_the_order_of_their_text()
    {
        var number = WrittenReport.Small().NumberOf("accounts SNZD NZD active 3");

        IsRefused(WrittenReport.Small().Change(lines => lines.Reverse(number - 1, 2)).Text, $"line {number + 1}:");
        IsRefused(
            WrittenReport.Small().Change(lines =>
            {
                lines.Insert(number - 1, lines[number + 1]);
                lines.RemoveAt(number + 2);
            }).Text,
            $"line {number + 1}:");
    }

    [Test]
    public void One_line_for_one_thing()
    {
        var report = WrittenReport.Small().With("customers person active 2", "customers person active 1", "customers person active 2");

        IsRefused(report.Text, "line 5:");
    }

    [Test]
    public void A_text_that_is_empty_or_cut_short_is_refused()
    {
        var small = WrittenReport.Small();

        IsRefused(string.Empty, "line 1:");
        IsRefused(small.Text[..^1], "line 57:", "line feed");
        IsRefused(string.Concat(small.Lines().TakeWhile(line => !line.StartsWith("trial-balance", StringComparison.Ordinal)).Select(line => line + "\n")), "line 48:");
        IsRefused(small.Text + "\n", "line 58:");
        IsRefused(small.Text.Replace("\n", "\r\n", StringComparison.Ordinal), "line 1:");
    }

    [Test]
    public void A_text_that_begins_with_a_byte_order_mark_or_is_no_UTF_8_is_refused()
    {
        IsRefused("\uFEFF" + WrittenReport.Small().Text, "line 1:", "byte order mark");
        var bytes = Encoding.UTF8.GetBytes(WrittenReport.Small().Text);
        bytes[20] = 0xFF;

        Assert.That(() => ControlReport.Read(bytes, D), Throws.TypeOf<ControlReportRefused>().With.Message.Contains("UTF-8"));
    }

    [Test]
    public void A_report_as_at_another_date_is_refused_with_both_dates()
    {
        var report = WrittenReport.Small();
        report.AsAt = "2026-12-04";

        IsRefused(report.Text, "2026-12-04", "2026-12-05");
    }

    /// <summary>R20, the table "A control report, held to itself": each figure is changed alone.</summary>
    [TestCase("customers person active 2", "customers person active 1", "customer-numbers 3 " + WrittenReport.CustomerNumbers)]
    [TestCase("accounts SNZD NZD active 3", "accounts SNZD NZD active 2", "account-numbers 4 " + WrittenReport.AccountNumbers)]
    [TestCase("balances NZD 3 2051.69", "balances NZD 2 2051.69", "accounts SNZD NZD active 3")]
    [TestCase("interest-as-at NZD none 3 0.00", "interest-as-at NZD none 3 0.01", "interest-not-posted NZD 0.00")]
    [TestCase("interest-not-posted USD 0.00", "interest-not-posted USD 0.01", "interest-as-at USD none 1 0.00")]
    [TestCase("gl 1010-NZD debit 2049.50", "gl 1010-NZD debit 2049.51", "trial-balance NZD 2052.16 2052.16")]
    [TestCase("gl 2030-NZD credit 0.47", "gl 2030-NZD credit 0.48", "trial-balance NZD 2052.16 2052.16")]
    [TestCase("trial-balance USD 500.00 500.00", "trial-balance USD 500.00 501.00", "gl 2010-USD credit 500.00")]
    [TestCase("balances USD 1 500.00", "balances USD 1 501.00", "gl 2010-USD credit 500.00")]
    [TestCase("check USD deposits agrees", "check USD deposits differs 500.00 499.00", "gl 2010-USD credit 500.00")]
    [TestCase("check USD movements agrees", "check USD movements differs 499.00 499.50", "balances USD 1 500.00")]
    [TestCase("gl 1010-NZD debit 2049.50", "gl 1010-NZD credit 2049.50", null)]
    [TestCase("gl 2900-NZD credit 0.00", "gl 2900-NZD debit 0.00", null)]
    public void A_figure_that_does_not_agree_with_the_others_is_refused_with_the_lines_that_were_compared(string line, string instead, string? with)
    {
        var report = WrittenReport.Small().With(line, instead);

        IsRefused(report.Text, $"{report.NumberOf(instead)}", with is null ? "side" : $"{report.NumberOf(with)}");
    }

    /// <summary>The figures of the sides, with the line that adds them up, agree with each other, and the check says that they do not differ.</summary>
    [Test]
    public void A_check_of_the_trial_balance_that_agrees_beside_two_figures_that_differ_is_refused()
    {
        var report = WrittenReport.Small();
        report.Gl["1010-USD"] = 501m;
        report.With("check USD trial-balance differs 501.00 500.00", "check USD trial-balance agrees");

        IsRefused(report.Text, $"{report.NumberOf("trial-balance USD 501.00 500.00")}", $"{report.NumberOf("check USD trial-balance agrees")}");
    }

    [Test]
    public void A_report_whose_trial_balance_or_running_balances_differ_is_refused()
    {
        var trial = WrittenReport.Small();
        trial.Gl["1010-NZD"] = 2050.5m;
        IsRefused(trial.Text, $"line {trial.NumberOf("check NZD trial-balance differs 2053.16 2052.16")}:", "trial-balance");

        var running = WrittenReport.Small();
        running.RunningBalances["USD"] = "1010-USD 2010-USD";
        IsRefused(running.Text, $"line {running.NumberOf("check USD running-balances differs 1010-USD 2010-USD")}:", "running-balances");
    }

    /// <summary>R21: a cleansing rule may change a balance, and says by how much.</summary>
    [Test]
    public void A_report_whose_deposits_and_movements_differ_is_read()
    {
        var report = WrittenReport.Small();
        report.Balances["NZD"] = 1000.215m;
        report.Movements["NZD"] = 2051.69m;

        var read = Read(report.Text);

        Assert.That(report.Lines(), Does.Contain("check NZD deposits differs 1000.215 2051.69").And.Contain("check NZD movements differs 2051.69 1000.215"));
        Assert.That(read.Of("balances")[0].Fields[2], Is.EqualTo("1000.215"));
    }

    /// <summary>Only a whole line would be its text: a figure and a word of a line are named.</summary>
    [Test]
    public void The_form_allows_an_amount_below_zero_and_one_with_up_to_six_places()
    {
        var report = WrittenReport.Small();
        report.Balances["NZD"] = -0.000001m;

        Assert.That(Read(report.Text).Of("balances")[0].Amount(2), Is.EqualTo(-0.000001m));
    }

    private static ControlReport Read(string text) => ControlReport.Read(Encoding.UTF8.GetBytes(text), D);

    /// <summary>The report is refused, each text is named, and no line of it is in the message.</summary>
    private static void IsRefused(string text, params string[] named)
    {
        var refused = Assert.Throws<ControlReportRefused>(() => Read(text));

        foreach (var name in named)
        {
            Assert.That(refused!.Message, Does.Contain(name));
        }

        Assert.That(text.Split('\n').Where(line => line.Length > 0 && refused!.Message.Contains(line, StringComparison.Ordinal)), Is.Empty, refused!.Message);
    }
}
