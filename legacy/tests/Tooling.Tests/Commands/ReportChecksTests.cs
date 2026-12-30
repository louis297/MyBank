using System.Text.RegularExpressions;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R16, R17: the four checks of each currency. Each case changes one thing the stand-in holds: the text is
/// written whole, the checks named differ and no other does, standard error names each with both figures, and the
/// verb exits with 3 (MG6 R36).
/// </summary>
public sealed partial class ReportChecksTests : ReportFixture
{
    private static readonly string[] Checks = ["deposits", "movements", "running-balances", "trial-balance"];

    [GeneratedRegex(@"-?\d+\.\d\d\b")]
    private static partial Regex AmountPattern();

    private FakeBank.Account FirstActive(string product) =>
        Bank.Accounts.Values.Where(account => account.Status == 300 && account.ProductId == Bank.Products[product] && account.Balance > 100m).OrderBy(account => account.Id).First();

    private string Figure(string kind, string key) =>
        LinesOf(kind).Single(line => line.StartsWith($"{kind} {key} ", StringComparison.Ordinal)).Split(' ')[^1];

    /// <summary>Runs the report and checks that exactly these checks differ, as R16 and R17 say.</summary>
    private async Task Differ(params (string Currency, string Name)[] differing)
    {
        var exit = await Report();

        var expected = from currency in new[] { "NZD", "USD" }
                       from name in Checks
                       select $"check {currency} {name} {(differing.Contains((currency, name)) ? "differs" : "agrees")}";
        Assert.That(LinesOf("check").Select(line => string.Join(' ', line.Split(' ').Take(4))), Is.EqualTo(expected), Error.ToString());
        Assert.That(LinesOf("check").Where(line => line.EndsWith(" agrees", StringComparison.Ordinal)).Count(), Is.EqualTo(8 - differing.Length));
        Assert.That(ReportLines[0], Is.EqualTo("control-report 2"));
        Assert.That(ReportLines[^1], Does.StartWith("check USD trial-balance "));
        Assert.That(ReportLines.Count(line => line.StartsWith("gl ", StringComparison.Ordinal)), Is.EqualTo(16));
        var errors = Error.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.That(errors, Has.Length.EqualTo(differing.Length));
        foreach (var (currency, name) in differing)
        {
            var line = errors.Single(error => error.Contains($" {name} ", StringComparison.Ordinal) && error.Contains(currency, StringComparison.Ordinal));
            // Both figures; or, for a running balance that is not computed, the one Fineract gave (R15).
            Assert.That(AmountPattern().Matches(line).Count + (line.Contains("not computed", StringComparison.Ordinal) ? 1 : 0), Is.GreaterThanOrEqualTo(2), line);
        }

        Assert.That(exit, Is.EqualTo(differing.Length == 0 ? 0 : 3));
    }

    [Test]
    public async Task On_the_stand_in_as_it_is_all_eight_checks_agree_and_the_verb_exits_with_0()
    {
        await Differ();

        Assert.That(Error.ToString(), Is.Empty);
    }

    [Test]
    public async Task A_balance_in_NZD_that_is_one_cent_higher_makes_deposits_and_movements_differ_for_NZD()
    {
        FirstActive("SNZD").BalanceShift = 0.01m;

        await Differ(("NZD", "deposits"), ("NZD", "movements"));

        var deposits = Error.ToString().Split(Environment.NewLine).Single(line => line.Contains(" deposits ", StringComparison.Ordinal));
        Assert.That(deposits, Does.Contain(Figure("balances", "NZD")).And.Contain(Figure("gl", "2010-NZD")));
        Assert.That(Figure("balances", "NZD"), Is.Not.EqualTo(Figure("gl", "2010-NZD")));
        Assert.That(LinesOf("check"), Has.Member($"check NZD deposits differs {Figure("balances", "NZD")} {Figure("gl", "2010-NZD")}"));
        Assert.That(LinesOf("check"), Has.Member($"check NZD movements differs {Figure("gl", "2010-NZD")} {Figure("balances", "NZD")}"));
    }

    [Test]
    public async Task A_deposit_in_USD_that_the_balance_does_not_count_makes_movements_differ_for_USD()
    {
        Bank.AddTransaction(FirstActive("SUSD"), FakeBank.Deposit, 40m, Tenth, "TEST-UNCOUNTED").Uncounted = true;

        await Differ(("USD", "movements"));
    }

    [Test]
    public async Task An_entry_in_1010_NZD_with_no_other_side_makes_trial_balance_differ_for_NZD_and_no_other_check()
    {
        Bank.AddJournalEntry("1010-NZD", Tenth, debit: true, 15m);
        Bank.RunJob();

        await Differ(("NZD", "trial-balance"));
    }

    [Test]
    public async Task When_the_job_has_not_run_since_the_last_entry_of_2010_USD_running_balances_differs_for_USD_and_names_it()
    {
        Bank.UncomputedEntries.Add(Bank.Entries.Last(entry => entry.GlCode == "2010-USD").Id);

        await Differ(("USD", "running-balances"));

        Assert.That(Error.ToString(), Does.Contain("2010-USD"));
        Assert.That(LinesOf("check"), Has.Member("check USD running-balances differs 2010-USD"));
    }

    [Test]
    public async Task A_running_balance_of_5010_NZD_one_higher_than_the_figure_of_Fineracts_report_makes_running_balances_differ_for_NZD()
    {
        Bank.RunningBalanceShifts["5010-NZD"] = 1.00m;

        await Differ(("NZD", "running-balances"));

        Assert.That(Error.ToString(), Does.Contain("5010-NZD"));
    }

    [Test]
    public async Task An_entry_in_a_Not_used_account_that_the_job_has_not_reached_shows_in_its_gl_line_and_makes_two_checks_differ()
    {
        Bank.AddJournalEntry("1900-NZD", Tenth, debit: true, 7.25m);

        await Differ(("NZD", "running-balances"), ("NZD", "trial-balance"));

        Assert.That(LinesOf("gl"), Has.Member("gl 1900-NZD debit 7.25"));
        Assert.That(Error.ToString(), Does.Contain("1900-NZD"));
    }

    [Test]
    public async Task A_hold_and_a_release_change_no_check()
    {
        var account = FirstActive("SUSD");
        var hold = Bank.AddTransaction(account, FakeBank.OnHold, 30m, Tenth, "TEST-HOLD");
        Bank.AddTransaction(account, FakeBank.OnHold, 20m, Tenth, "TEST-HOLD-2");
        hold.ReleaseTransactionId = Bank.AddTransaction(account, FakeBank.Release, 30m, Tenth, "TEST-RELEASE").Id;

        await Differ();

        Assert.That(account.OnHoldAmount, Is.EqualTo(20m));
    }

    [Test]
    public async Task A_reversed_deposit_held_with_the_balance_and_the_GL_as_they_were_before_it_changes_no_check()
    {
        Bank.AddTransaction(FirstActive("SNZD"), FakeBank.Deposit, 500m, Tenth, "TEST-REVERSED").Reversed = true;

        await Differ();

        Assert.That(LinesOf("reversed"), Has.Member("reversed 2026-11-10 deposit 1"));
    }
}
