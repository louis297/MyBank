namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG5 R7, R18, R19: the text of a control report. Logic alone, with no handler: a report is made from figures of
/// the test's own.
/// </summary>
public sealed class ControlReportTests
{
    private const string Nothing = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static readonly Currency Nzd = CurrencyTable.Find("NZD")!;
    private static readonly Currency Usd = CurrencyTable.Find("USD")!;
    private static readonly DateOnly Ninth = new(2026, 11, 9);
    private static readonly DateOnly Tenth = new(2026, 11, 10);

    private static readonly string[] Kinds =
    [
        "control-report", "as-at", "customers", "customer-numbers", "tax-numbers", "accounts", "blocked", "account-numbers", "transactions",
        "reversed", "sum", "balances", "on-hold", "interest-not-posted", "interest-as-at", "gl", "trial-balance", "check",
    ];

    private static readonly string[] CorporateAccounts =
    [
        "99-0001-0000002-000", "99-0001-0000002-001", "99-0001-0000010-000",
        "99-0001-0000010-001", "99-0001-0000029-000", "99-0001-0000029-001",
    ];

    /// <summary>The sixteen GL accounts of the chart, as Fineract would list them.</summary>
    public static IReadOnlyList<ReportedGlAccount> Chart =>
        [.. ReferenceData.GlAccounts.Select(account => new ReportedGlAccount(account.Code, account.Type))];

    private static ReportedTransaction T(DateOnly date, string kind, decimal amount, EntryType entry, bool reversed = false) =>
        new(date, kind, amount, entry, reversed);

    private static ReportedAccount Account(string? number, string product, string currency, decimal balance, params ReportedTransaction[] transactions) =>
        new(number, product, currency, "active", balance, 0m, 0m, null, transactions);

    private static ReportFigures Empty => new(Tenth, [], [], Chart, [], []);

    /// <summary>Figures of every kind, whose checks all agree.</summary>
    private static ReportFigures Full => new(
        Tenth,
        [
            new("person", "active", "C000001"),
            new("entity", "active", "C000002") { HasTaxNumber = true },
            new("person", "active", "C000003"),
            new("none", "pending", null),
        ],
        [
            new("99-0001-0000001-000", "SNZD", "NZD", "active", 72.50m, 10m, 0.40m, Ninth,
            [
                T(Ninth, "deposit", 100m, EntryType.Credit),
                T(Tenth, "withdrawal", 30m, EntryType.Debit),
                T(Tenth, "interestPosting", 3m, EntryType.Credit),
                T(Tenth, "withholdTax", 0.50m, EntryType.Debit),
                T(Tenth, "onHold", 10m, EntryType.Credit),
                T(Ninth, "deposit", 5m, EntryType.Credit, reversed: true),
            ]),
            new("99-0001-0000002-000", "CUSD", "USD", "active", 250m, 0m, 0m, null, [T(Ninth, "deposit", 250m, EntryType.Credit)]),
            new("99-0001-0000003-000", "SNZD", "NZD", "closed", 0m, 0m, 0m, null, []) { SubStatus = "blockDebit" },
        ],
        Chart,
        [
            new("1010-NZD", 70m, null), new("2010-NZD", null, 72.50m), new("2030-NZD", null, 0.50m),
            new("5010-NZD", 3m, null), new("1010-USD", 250m, null), new("2010-USD", null, 250m),
        ],
        [
            new("1010-NZD", 70m), new("2010-NZD", 72.50m), new("2030-NZD", 0.50m),
            new("5010-NZD", 3m), new("1010-USD", 250m), new("2010-USD", 250m),
        ]);

    /// <summary>The same figures, each list in the opposite order.</summary>
    private static ReportFigures Reversed(ReportFigures figures) => figures with
    {
        Customers = [.. figures.Customers.Reverse()],
        Accounts = [.. figures.Accounts.Reverse().Select(account => account with { Transactions = [.. account.Transactions.Reverse()] })],
        GlAccounts = [.. figures.GlAccounts.Reverse()],
        TrialBalance = [.. figures.TrialBalance.Reverse()],
        LatestEntries = [.. figures.LatestEntries.Reverse()],
    };

    private static string[] Lines(ControlReport report) => report.Text.Split('\n')[..^1];

    private static string FirstWord(string line) => line[..line.IndexOf(' ', StringComparison.Ordinal)];

    [Test]
    public void A_report_with_nothing_has_the_37_lines_of_the_form()
    {
        var report = ControlReport.Make(Empty);

        Assert.That(report.Text, Is.EqualTo(string.Concat(new[]
        {
            "control-report 2",
            "as-at 2026-11-10",
            $"customer-numbers 0 {Nothing}",
            "tax-numbers 0",
            $"account-numbers 0 {Nothing}",
            "balances NZD 0 0.00",
            "balances USD 0 0.00",
            "on-hold NZD 0 0.00",
            "on-hold USD 0 0.00",
            "interest-not-posted NZD 0.00",
            "interest-not-posted USD 0.00",
            "gl 1010-NZD debit 0.00",
            "gl 1010-USD debit 0.00",
            "gl 1900-NZD debit 0.00",
            "gl 1900-USD debit 0.00",
            "gl 2010-NZD credit 0.00",
            "gl 2010-USD credit 0.00",
            "gl 2030-NZD credit 0.00",
            "gl 2030-USD credit 0.00",
            "gl 2900-NZD credit 0.00",
            "gl 2900-USD credit 0.00",
            "gl 4900-NZD credit 0.00",
            "gl 4900-USD credit 0.00",
            "gl 5010-NZD debit 0.00",
            "gl 5010-USD debit 0.00",
            "gl 5900-NZD debit 0.00",
            "gl 5900-USD debit 0.00",
            "trial-balance NZD 0.00 0.00",
            "trial-balance USD 0.00 0.00",
            "check NZD deposits agrees",
            "check NZD movements agrees",
            "check NZD running-balances agrees",
            "check NZD trial-balance agrees",
            "check USD deposits agrees",
            "check USD movements agrees",
            "check USD running-balances agrees",
            "check USD trial-balance agrees",
        }.Select(line => line + "\n"))));
        Assert.That(Lines(report), Has.Length.EqualTo(37));
        Assert.That(report.Differs, Is.False);
    }

    [Test]
    public void Figures_of_every_kind_give_the_lines_under_the_rules()
    {
        var report = ControlReport.Make(Full);

        Assert.That(Lines(report), Is.EqualTo(new[]
        {
            "control-report 2",
            "as-at 2026-11-10",
            "customers entity active 1",
            "customers none pending 1",
            "customers person active 2",
            $"customer-numbers 3 {Digest.Of(["C000001", "C000002", "C000003"]).Sha256}",
            "tax-numbers 1",
            "accounts CUSD USD active 1",
            "accounts SNZD NZD active 1",
            "accounts SNZD NZD closed 1",
            "blocked blockDebit 1",
            $"account-numbers 3 {Digest.Of(["99-0001-0000001-000", "99-0001-0000002-000", "99-0001-0000003-000"]).Sha256}",
            "transactions 2026-11-09 deposit 2",
            "transactions 2026-11-10 interestPosting 1",
            "transactions 2026-11-10 onHold 1",
            "transactions 2026-11-10 withdrawal 1",
            "transactions 2026-11-10 withholdTax 1",
            "reversed 2026-11-09 deposit 1",
            "sum NZD deposit 1 100.00",
            "sum NZD interestPosting 1 3.00",
            "sum NZD onHold 1 10.00",
            "sum NZD withdrawal 1 30.00",
            "sum NZD withholdTax 1 0.50",
            "sum USD deposit 1 250.00",
            "balances NZD 2 72.50",
            "balances USD 1 250.00",
            "on-hold NZD 1 10.00",
            "on-hold USD 0 0.00",
            "interest-not-posted NZD 0.40",
            "interest-not-posted USD 0.00",
            "interest-as-at NZD 2026-11-09 1 0.40",
            "interest-as-at NZD none 1 0.00",
            "interest-as-at USD none 1 0.00",
            "gl 1010-NZD debit 70.00",
            "gl 1010-USD debit 250.00",
            "gl 1900-NZD debit 0.00",
            "gl 1900-USD debit 0.00",
            "gl 2010-NZD credit 72.50",
            "gl 2010-USD credit 250.00",
            "gl 2030-NZD credit 0.50",
            "gl 2030-USD credit 0.00",
            "gl 2900-NZD credit 0.00",
            "gl 2900-USD credit 0.00",
            "gl 4900-NZD credit 0.00",
            "gl 4900-USD credit 0.00",
            "gl 5010-NZD debit 3.00",
            "gl 5010-USD debit 0.00",
            "gl 5900-NZD debit 0.00",
            "gl 5900-USD debit 0.00",
            "trial-balance NZD 73.00 73.00",
            "trial-balance USD 250.00 250.00",
            "check NZD deposits agrees",
            "check NZD movements agrees",
            "check NZD running-balances agrees",
            "check NZD trial-balance agrees",
            "check USD deposits agrees",
            "check USD movements agrees",
            "check USD running-balances agrees",
            "check USD trial-balance agrees",
        }));
        Assert.That(report.Differs, Is.False);
    }

    [Test]
    public void The_kinds_of_line_come_in_the_order_of_the_form_whatever_the_order_of_the_figures()
    {
        foreach (var figures in new[] { Full, Reversed(Full) })
        {
            var words = Lines(ControlReport.Make(figures)).Select(FirstWord).ToList();

            var kinds = words.Where((word, index) => index == 0 || words[index - 1] != word);
            Assert.That(kinds, Is.EqualTo(Kinds));
        }
    }

    [Test]
    public void Within_a_kind_the_lines_are_in_ordinal_order()
    {
        var lines = Lines(ControlReport.Make(Reversed(Full)));

        Assert.That(Array.IndexOf(lines, "customers entity active 1"), Is.LessThan(Array.IndexOf(lines, "customers person active 2")));
        Assert.That(Array.IndexOf(lines, "transactions 2026-11-09 deposit 2"), Is.LessThan(Array.IndexOf(lines, "transactions 2026-11-10 withdrawal 1")));
        Assert.That(Array.IndexOf(lines, "interest-as-at NZD 2026-11-09 1 0.40"), Is.LessThan(Array.IndexOf(lines, "interest-as-at NZD none 1 0.00")));
        Assert.That(Array.IndexOf(lines, "gl 1010-USD debit 250.00"), Is.LessThan(Array.IndexOf(lines, "gl 1900-NZD debit 0.00")));
        foreach (var kind in Kinds)
        {
            var ofKind = lines.Where(line => FirstWord(line) == kind).ToList();
            Assert.That(ofKind, Is.EqualTo(ofKind.Order(StringComparer.Ordinal)), kind);
        }
    }

    [Test]
    public void The_same_figures_in_two_orders_give_the_same_text()
    {
        Assert.That(ControlReport.Make(Reversed(Full)).Text, Is.EqualTo(ControlReport.Make(Full).Text));
    }

    [Test]
    public void Every_line_ends_with_a_line_feed_and_no_line_has_two_spaces_together_or_ends_with_one()
    {
        var text = ControlReport.Make(Full).Text;

        Assert.That(text, Does.EndWith("\n"));
        Assert.That(text, Does.Not.Contain("\r"));
        Assert.That(text, Does.Not.Contain("  "));
        Assert.That(text, Does.Not.Contain(" \n"));
        Assert.That(text, Does.Not.Contain("\n\n"));
    }

    [TestCase("2421927.74", "2421927.74")]
    [TestCase("0", "0.00")]
    [TestCase("0.01", "0.01")]
    [TestCase("-12", "-12.00")]
    [TestCase("261.350000", "261.35")]
    [TestCase("4919.204000", "4919.204")]
    [TestCase("0.000001", "0.000001")]
    [TestCase("-0.0050", "-0.005")]
    public void An_amount_is_written_with_the_decimal_places_of_its_currency_and_with_more_as_far_as_they_are_not_zeros(string value, string text)
    {
        var amount = new ExactAmount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), Nzd);

        Assert.That(amount.Text, Is.EqualTo(text));
    }

    [Test]
    public void Amounts_of_one_currency_add_up_exactly_and_two_currencies_are_not_added()
    {
        var sum = new ExactAmount(0.10m, Nzd).Plus(new ExactAmount(0.20m, Nzd));

        Assert.That(sum.Value, Is.EqualTo(0.30m));
        Assert.That(sum.SameAs(new ExactAmount(0.3m, Nzd)), Is.True);
        Assert.That(new ExactAmount(1m, Nzd).Minus(new ExactAmount(0.25m, Nzd)).Value, Is.EqualTo(0.75m));
        Assert.Throws<InvalidOperationException>(() => new ExactAmount(1m, Nzd).Plus(new ExactAmount(1m, Usd)));
    }

    /// <summary>MG6 R35.</summary>
    [Test]
    public void A_balance_with_three_decimal_places_is_written_with_three_and_two_that_add_up_to_whole_cents_with_two()
    {
        var one = Empty with { Accounts = [Account("99-0001-0000001-000", "SNZD", "NZD", 4919.204000m)] };
        var two = Empty with { Accounts = [Account("99-0001-0000001-000", "SNZD", "NZD", 1.004m), Account("99-0001-0000002-000", "SNZD", "NZD", 2.006m)] };

        Assert.That(Lines(ControlReport.Make(one)), Has.Member("balances NZD 1 4919.204"));
        Assert.That(Lines(ControlReport.Make(two)), Has.Member("balances NZD 2 3.01"));
    }

    [Test]
    public void No_figure_is_refused_for_its_decimal_places()
    {
        var figures = Empty with
        {
            Accounts =
            [
                Account("99-0001-0000001-000", "SNZD", "NZD", 0.005m, T(Ninth, "deposit", 0.004m, EntryType.Credit), T(Ninth, "deposit", 0.0051m, EntryType.Credit))
                    with { OnHold = 0.0001m, InterestNotPosted = 0.123456m },
            ],
            TrialBalance = [new("2010-NZD", null, 0.000001m)],
            LatestEntries = [new("2010-NZD", 0.000001m)],
        };

        var lines = Lines(ControlReport.Make(figures));

        Assert.That(lines, Is.SupersetOf(new[]
        {
            "sum NZD deposit 2 0.0091", "balances NZD 1 0.005", "on-hold NZD 1 0.0001", "interest-not-posted NZD 0.123456",
            "gl 2010-NZD credit 0.000001", "trial-balance NZD 0.00 0.000001", "check NZD running-balances agrees",
        }));
    }

    [Test]
    public void An_amount_in_a_currency_the_table_does_not_have_is_refused()
    {
        var figures = Empty with { Accounts = [Account("99-0001-0000001-000", "SAUD", "AUD", 10m)] };

        var refused = Assert.Throws<ReportRefused>(() => ControlReport.Make(figures));

        Assert.That(refused!.Message, Does.Contain("AUD").And.Contain("99-0001-0000001-000"));
    }

    [Test]
    public void The_SHA_256_of_the_six_corporate_account_numbers_in_any_order_and_of_no_number_are_the_figures_under_the_rules()
    {
        Assert.That(Digest.Of(CorporateAccounts), Is.EqualTo(new Digest(6, "173b0aa3808cb8b10d38da123ef2df7bbb639b9d49995542943544bff79f7c84")));
        Assert.That(Digest.Of(CorporateAccounts.Reverse()), Is.EqualTo(Digest.Of(CorporateAccounts)));
        Assert.That(Digest.Of([CorporateAccounts[3], CorporateAccounts[0], CorporateAccounts[5], CorporateAccounts[1], CorporateAccounts[4], CorporateAccounts[2]]), Is.EqualTo(Digest.Of(CorporateAccounts)));
        Assert.That(Digest.Of([]), Is.EqualTo(new Digest(0, Nothing)));
    }

    [Test]
    public void The_account_numbers_line_holds_the_count_and_the_SHA_256_and_an_account_with_no_number_is_not_in_it()
    {
        var figures = Empty with
        {
            Accounts = [.. CorporateAccounts.Select(number => Account(number, "CNZD", "NZD", 0m)), Account(null, "CNZD", "NZD", 0m)],
        };

        var lines = Lines(ControlReport.Make(figures));

        Assert.That(lines, Has.Member("account-numbers 6 173b0aa3808cb8b10d38da123ef2df7bbb639b9d49995542943544bff79f7c84"));
        Assert.That(lines, Has.Member("accounts CNZD NZD active 7"));
    }

    [Test]
    public void A_line_whose_count_is_zero_is_left_out_unless_the_form_always_has_it()
    {
        var words = Lines(ControlReport.Make(Empty)).Select(FirstWord).ToList();

        Assert.That(words, Has.None.AnyOf("customers", "accounts", "blocked", "transactions", "reversed", "sum", "interest-as-at"));
        Assert.That(words.Distinct(), Is.EqualTo(new[]
        {
            "control-report", "as-at", "customer-numbers", "tax-numbers", "account-numbers", "balances", "on-hold", "interest-not-posted", "gl", "trial-balance", "check",
        }));
    }

    [Test]
    public void A_check_that_differs_is_written_differs_and_the_report_then_differs()
    {
        var figures = Full with { TrialBalance = [.. Full.TrialBalance.Where(row => row.GlCode != "2030-NZD")] };

        var report = ControlReport.Make(figures);

        Assert.That(Lines(report), Has.Member("check NZD trial-balance differs 73.00 72.50"));
        Assert.That(Lines(report), Has.Member("check NZD running-balances differs 2030-NZD"));
        Assert.That(Lines(report), Has.Member("check USD trial-balance agrees"));
        Assert.That(report.Differs, Is.True);
        var differing = report.Checks.Where(check => !check.Agrees).Select(check => (check.Currency, check.Name));
        Assert.That(differing, Is.EquivalentTo(new[] { ("NZD", "trial-balance"), ("NZD", "running-balances") }));
        Assert.That(report.Checks.Single(check => check is { Currency: "NZD", Name: "trial-balance" }).Explanation, Does.Contain("73.00").And.Contain("72.50"));
    }

    /// <summary>MG6 R34: the two figures of a check that differs, in the order of the table of R16.</summary>
    [Test]
    public void A_balance_that_is_not_what_the_GL_and_the_transactions_give_is_in_the_lines_of_two_checks_with_both_figures()
    {
        var figures = Full with { Accounts = [.. Full.Accounts.Select(account => account.Product == "CUSD" ? account with { Balance = -37.50m } : account)] };

        var lines = Lines(ControlReport.Make(figures));

        Assert.That(lines, Has.Member("check USD deposits differs -37.50 250.00"));
        Assert.That(lines, Has.Member("check USD movements differs 250.00 -37.50"));
        Assert.That(lines.Where(line => line.StartsWith("check ", StringComparison.Ordinal) && line.Contains(" differs", StringComparison.Ordinal)).Count(), Is.EqualTo(2));
    }

    [Test]
    public void The_running_balances_that_differ_are_named_in_the_order_of_the_chart()
    {
        var figures = Full with { LatestEntries = [.. Full.LatestEntries.Select(entry => entry.GlCode is "5010-NZD" or "1010-NZD" ? entry with { RunningBalance = null } : entry)] };

        Assert.That(Lines(ControlReport.Make(figures)), Has.Member("check NZD running-balances differs 1010-NZD 5010-NZD"));
    }

    [Test]
    public void Each_sub_status_that_occurs_has_one_line_with_the_number_of_its_accounts()
    {
        var figures = Empty with
        {
            Accounts =
            [
                Account("99-0001-0000001-000", "SNZD", "NZD", 0m) with { SubStatus = "blockDebit" },
                Account("99-0001-0000002-000", "SNZD", "NZD", 0m) with { SubStatus = "block" },
                Account("99-0001-0000003-000", "SUSD", "USD", 0m) with { SubStatus = "blockDebit" },
                Account("99-0001-0000004-000", "SUSD", "USD", 0m),
            ],
        };

        Assert.That(Lines(ControlReport.Make(figures)).Where(line => FirstWord(line) == "blocked"), Is.EqualTo(new[] { "blocked block 1", "blocked blockDebit 2" }));
    }
}
