using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R7 to R9, and PE5 R8: the things by which an account differs from its records, and by which a GL account does not agree, and what a proof run says of them, with no database.</summary>
public sealed class AccountDifferenceTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly GlAccountNumber Deposits = GlAccountNumber.Of("2010-NZD");
    private static readonly GlAccountNumber Savings = GlAccountNumber.Of("2020-NZD");

    private static Money NzdOf(decimal amount) => Money.Of(amount, Nzd);

    private static AccountTotal Lines(decimal credits, decimal debits, long lines, long last, GlAccountNumber? against = null, string currency = "NZD", BusinessDate? lastMovement = null) =>
        new(AccountId.Of(7), against ?? Deposits, Money.Of(debits, Currency.FromCode(currency)), Money.Of(credits, Currency.FromCode(currency)), lines, LineNumber.Of(last), lastMovement);

    private static AccountRecords Records(params AccountTotal[] lines) => new(Deposits, Nzd, lines, NzdOf(0m), LastChangeTo: null, FreezesInPlace: [], OpenedOn, LastMadeOpenOn: null, BroughtUnusedSince: null);

    /// <summary>The records of an account that holds 100.00 by one line, and what its holds, its account freezes and its changes of state say.</summary>
    private static AccountRecords Restrained(decimal holds = 0m, AccountState? lastChangeTo = null, params long[] freezes) =>
        Records(Lines(100m, 0m, 1, 1)) with { HoldsInPlace = NzdOf(holds), LastChangeTo = lastChangeTo, FreezesInPlace = [.. freezes.Select(AccountFreezeId.Of)] };

    private static IReadOnlyList<string> Words(AccountBalance? row, AccountRecords? records) => [.. AccountRecords.Differences(row, records).Select(its => its.Word())];

    private static readonly BusinessDate OpenedOn = BusinessDate.Of(2026, 11, 1);

    private static AccountBalance Row(decimal kept, long lastLineNumber) => AccountBalance.Of(NzdOf(kept), lastLineNumber, OpenedOn);

    /// <summary>The balance row of an account that holds 100.00 by one line.</summary>
    private static AccountBalance Row(
        decimal kept = 100m, decimal onHold = 0m, AccountState state = AccountState.Open, long? freeze = null, BusinessDate? unusedSince = null) =>
        AccountBalance.Of(NzdOf(kept), 1, NzdOf(onHold), state, freeze is { } id ? new AccountFreezeInPlace(AccountFreezeId.Of(id), FreezeBlocks.Debits) : null, unusedSince ?? OpenedOn);

    [Test]
    public void A_balance_row_that_says_what_the_records_say_differs_by_nothing()
    {
        Assert.That(Words(Row(100m, 3), Records(Lines(130m, 30m, 3, 3))), Is.Empty);
        Assert.That(Words(Row(-30m, 1), Records(Lines(0m, 30m, 1, 1))), Is.Empty);
        Assert.That(Words(Row(0m, 0), Records()), Is.Empty, "no line names it");
        Assert.That(Words(Row(onHold: 30m, state: AccountState.Dormant, freeze: 4), Restrained(30m, AccountState.Dormant, 4)), Is.Empty);
        Assert.That(Words(Row(), Restrained(lastChangeTo: AccountState.Open)), Is.Empty, "it was dormant, and is open again");
    }

    [Test]
    public void An_account_id_that_no_account_has_and_an_account_with_no_balance_row_are_each_given_alone()
    {
        Assert.That(Words(row: null, records: null), Is.EqualTo(new[] { "noAccount" }));
        Assert.That(Words(row: null, Records(Lines(100m, 0m, 1, 2, Savings))), Is.EqualTo(new[] { "noBalanceRow" }));
    }

    [Test]
    public void Lines_against_two_GL_accounts_differ_by_the_GL_account()
    {
        var records = Records(Lines(100m, 0m, 1, 1), Lines(10m, 0m, 1, 2, Savings));

        Assert.That(Words(Row(110m, 2), records), Is.EqualTo(new[] { "glAccount" }));
        Assert.That(records.LinesBalance, Is.EqualTo(NzdOf(110m)), "every line that names it");
    }

    [Test]
    public void A_line_in_another_currency_differs_by_the_GL_account_and_is_not_added_up()
    {
        var records = Records(Lines(100m, 0m, 1, 1), Lines(10m, 0m, 1, 2, GlAccountNumber.Of("2010-USD"), "USD"));

        Assert.That(Words(Row(100m, 2), records), Is.EqualTo(new[] { "glAccount" }));
        Assert.That(records.LinesBalance, Is.EqualTo(NzdOf(100m)));
    }

    [TestCase(2, 2, 3)]
    [TestCase(3, 4, 3)]
    [TestCase(3, 4, 4)]
    public void Line_numbers_that_the_last_one_of_the_row_does_not_say_differ(long lines, long highest, long last) =>
        Assert.That(Words(Row(100m, last), Records(Lines(100m, 0m, lines, highest))), Is.EqualTo(new[] { "lineNumbers" }));

    [Test]
    public void A_row_of_an_account_that_no_line_names_has_the_last_line_number_0() =>
        Assert.That(Words(Row(0m, 1), Records()), Is.EqualTo(new[] { "lineNumbers" }));

    [Test]
    public void A_kept_balance_that_is_not_the_balance_of_the_lines_differs()
    {
        Assert.That(Words(Row(100.01m, 1), Records(Lines(100m, 0m, 1, 1))), Is.EqualTo(new[] { "keptBalance" }));
        Assert.That(Words(Row(0.01m, 0), Records()), Is.EqualTo(new[] { "keptBalance" }));
    }

    [Test]
    public void All_that_hold_are_given_in_their_order() =>
        Assert.That(Words(Row(5m, 9), Records(Lines(100m, 0m, 1, 1, Savings))), Is.EqualTo(new[] { "glAccount", "lineNumbers", "keptBalance" }));

    [TestCase(30, 20)]
    [TestCase(0, 20)]
    [TestCase(20, 0)]
    public void An_amount_on_hold_that_is_not_the_holds_in_place_differs(decimal onHold, decimal inPlace) =>
        Assert.That(Words(Row(onHold: onHold), Restrained(inPlace)), Is.EqualTo(new[] { "amountOnHold" }));

    [TestCase(AccountState.Dormant, null)]
    [TestCase(AccountState.Open, AccountState.Dormant)]
    [TestCase(AccountState.Closed, AccountState.Open)]
    public void A_state_that_the_last_change_did_not_go_to_differs(AccountState state, AccountState? lastChangeTo) =>
        Assert.That(Words(Row(state: state), Restrained(lastChangeTo: lastChangeTo)), Is.EqualTo(new[] { "accountState" }));

    [TestCase(null, new long[] { 4 })]
    [TestCase(4L, new long[] { })]
    [TestCase(4L, new long[] { 5 })]
    [TestCase(4L, new long[] { 4, 5 })]
    [TestCase(null, new long[] { 4, 5 })]
    public void An_account_freeze_that_is_not_the_one_in_place_differs(long? named, long[] inPlace) =>
        Assert.That(Words(Row(freeze: named), Restrained(freezes: inPlace)), Is.EqualTo(new[] { "accountFreeze" }));

    /// <summary>PE5 R8. A date is the day of November 2026, and none is no movement, or no change to open. The account was opened on the first.</summary>
    [TestCase(null, null, 1)]
    [TestCase(9, null, 9)]
    [TestCase(null, 7, 7)]
    [TestCase(9, 7, 9)]
    [TestCase(5, 7, 7)]
    [TestCase(1, null, 1)]
    public void The_date_by_the_records_is_the_latest_of_the_three(int? lastMovement, int? madeOpen, int since)
    {
        static BusinessDate? November(int? day) => day is { } its ? BusinessDate.Of(2026, 11, its) : null;
        var records = Records(Lines(100m, 0m, 1, 1, lastMovement: November(lastMovement))) with { LastMadeOpenOn = November(madeOpen) };
        var byTheRecords = November(since)!.Value;

        Assert.That(records.UnusedSince, Is.EqualTo(byTheRecords));
        Assert.That(Words(Row(unusedSince: byTheRecords), records), Is.Empty);
        foreach (var other in new[] { byTheRecords.AddDays(-1), byTheRecords.AddDays(1) })
        {
            Assert.That(Words(Row(unusedSince: other), records), Is.EqualTo(new[] { "unusedSince" }), $"{other}");
        }
    }

    /// <summary>MG3 R18: the day that an account brought stands in the place of its opening date, which is not among the dates of such an account.</summary>
    [TestCase(null, null, "2025-09-09")]
    [TestCase(9, null, "2026-11-09")]
    [TestCase(null, 7, "2026-11-07")]
    [TestCase(5, 7, "2026-11-07")]
    public void The_day_that_an_account_brought_stands_in_the_place_of_its_opening_date(int? lastMovement, int? madeOpen, string since)
    {
        static BusinessDate? November(int? day) => day is { } its ? BusinessDate.Of(2026, 11, its) : null;
        var records = Records(Lines(100m, 0m, 1, 1, lastMovement: November(lastMovement))) with
        {
            LastMadeOpenOn = November(madeOpen), BroughtUnusedSince = BusinessDate.Of(2025, 9, 9),
        };

        Assert.That(records.UnusedSince.ToString(), Is.EqualTo(since));
        Assert.That(Words(Row(unusedSince: records.UnusedSince), records), Is.Empty);
        Assert.That(Words(Row(), records), Is.EqualTo(new[] { "unusedSince" }), "the opening date");
    }

    [Test]
    public void The_last_movement_is_the_latest_of_the_lines_against_every_GL_account()
    {
        var (early, late) = (OpenedOn.AddDays(2), OpenedOn.AddDays(8));

        Assert.That(Records(Lines(1m, 0m, 1, 1, lastMovement: late), Lines(1m, 0m, 1, 2, Savings, lastMovement: early)).UnusedSince, Is.EqualTo(late));
        Assert.That(Records().UnusedSince, Is.EqualTo(OpenedOn), "no line names it");
    }

    [Test]
    public void What_the_row_says_of_the_account_comes_after_the_kept_balance() =>
        Assert.That(
            Words(Row(100.01m, 30m, AccountState.Dormant, 4, OpenedOn.AddDays(1)), Restrained(20m)),
            Is.EqualTo(new[] { "keptBalance", "amountOnHold", "accountState", "accountFreeze", "unusedSince" }));

    [TestCase(0, 0, 0, ProvedBooks.Agree)]
    [TestCase(1, 0, 0, ProvedBooks.Differ)]
    [TestCase(0, 1, 0, ProvedBooks.Differ)]
    [TestCase(0, 0, 101, ProvedBooks.Differ)]
    public void The_books_agree_exactly_when_the_three_counts_are_zero(int currencies, int glAccounts, int accounts, ProvedBooks books) =>
        Assert.That(ProofFindings.Of(currencies, glAccounts, accounts).Books, Is.EqualTo(books));

    [TestCase(-1, 0, 0)]
    [TestCase(0, -1, 0)]
    [TestCase(0, 0, -1)]
    public void A_count_is_never_below_zero(int currencies, int glAccounts, int accounts) =>
        Assert.That(() => ProofFindings.Of(currencies, glAccounts, accounts), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [TestCase(400, 400, 0, true)]
    [TestCase(400.01, 400, 0.01, false)]
    [TestCase(-100, -100, 0, true)]
    [TestCase(-100, 100, -200, false)]
    public void A_GL_account_agrees_when_the_kept_balances_under_it_are_its_balance(decimal kept, decimal gl, decimal difference, bool agrees)
    {
        var comparison = new GlAccountComparison(Deposits, 3, NzdOf(kept), NzdOf(gl));

        Assert.That((comparison.Currency, comparison.Difference, comparison.Agrees), Is.EqualTo((Nzd, NzdOf(difference), agrees)));
    }
}
