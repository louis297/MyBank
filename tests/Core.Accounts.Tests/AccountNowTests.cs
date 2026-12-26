using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R5, R7, R10, R13 and R16, and PE5 R5: what an account is now, with no database.</summary>
public sealed class AccountNowTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate Opened = BusinessDate.Of(2026, 11, 1);
    private static readonly BusinessDate Later = BusinessDate.Of(2026, 11, 9);

    private static AccountBalance Balance(decimal kept, decimal onHold, string currency = "NZD") =>
        AccountBalance.Of(Money.Of(kept, Currency.FromCode(currency)), 1, Money.Of(onHold, Currency.FromCode(currency)), AccountState.Open, freeze: null, Opened);

    [TestCase(500, 120, "NZD", 380)]
    [TestCase(500, 0, "NZD", 500)]
    [TestCase(100, 100, "NZD", 0)]
    [TestCase(50, 80, "NZD", -30)]
    [TestCase(-80, 0, "NZD", -80)]
    [TestCase(100, 40, "JPY", 60)]
    public void The_available_balance_is_the_kept_balance_less_the_amount_on_hold(int kept, int onHold, string currency, int available) =>
        Assert.That(Balance(kept, onHold, currency).Available, Is.EqualTo(Money.Of(available, Currency.FromCode(currency))));

    [Test]
    public void An_account_covers_what_is_available_and_no_more()
    {
        Assert.That(Balance(500m, 120m).Covers(Money.Of(380m, Nzd)), Is.True);
        Assert.That(Balance(500m, 120m).Covers(Money.Of(380.01m, Nzd)), Is.False);
    }

    [Test]
    public void The_amount_on_hold_is_raised_by_a_hold_and_lowered_by_its_release()
    {
        var one = Balance(500m, 0m).WithHold(Money.Of(120m, Nzd));
        var two = one.WithHold(Money.Of(80m, Nzd));

        Assert.That((one.OnHold, two.OnHold), Is.EqualTo((Money.Of(120m, Nzd), Money.Of(200m, Nzd))));
        Assert.That(two.WithoutHold(Money.Of(120m, Nzd)), Is.EqualTo(Balance(500m, 80m)), "nothing else moved");
        Assert.That(() => Balance(500m, 30m).WithoutHold(Money.Of(40m, Nzd)), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Balance(500m, -0.01m), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void An_amount_on_hold_in_another_currency_than_the_kept_balance_is_no_balance() =>
        Assert.That(
            () => AccountBalance.Of(Money.Of(100m, Nzd), 1, Money.Of(30m, Currency.FromCode("USD")), AccountState.Open, freeze: null, Opened),
            Throws.InstanceOf<ArgumentException>());

    [Test]
    public void A_posting_moves_the_kept_balance_and_nothing_else_of_what_the_account_is()
    {
        var (id, deposits, freeze) = (AccountId.Of(1), GlAccountNumber.Of("2010-NZD"), new AccountFreezeInPlace(AccountFreezeId.Of(7), FreezeBlocks.Debits));
        var before = AccountBalance.Of(Money.Of(100m, Nzd), 1, Money.Of(30m, Nzd), AccountState.Dormant, freeze, Opened);

        var after = before.After(id, [PostingLine.Of(deposits, Side.Credit, Money.Of(50m, Nzd), id, LineNumber.Of(2))]);

        Assert.That(after, Is.EqualTo(AccountBalance.Of(Money.Of(150m, Nzd), 2, Money.Of(30m, Nzd), AccountState.Dormant, freeze, Opened)), "the date too: that a posting is a use is for who made it to say");
    }

    [Test]
    public void An_account_goes_to_a_state_that_its_own_can_be_left_for_and_to_no_other()
    {
        var open = AccountBalance.OfANewAccount(Nzd, Opened);
        var closed = open.InState(AccountState.Dormant, Opened).InState(AccountState.Closed, Opened);

        Assert.That((open.State, closed.State, closed.Kept, closed.OnHold), Is.EqualTo((AccountState.Open, AccountState.Closed, open.Kept, open.OnHold)));
        Assert.That(() => open.InState(AccountState.Open, Opened), Throws.ArgumentException);
        Assert.That(() => closed.InState(AccountState.Open, Opened), Throws.ArgumentException);
    }

    [Test]
    public void A_use_moves_the_date_since_which_an_account_is_unused_and_nothing_else()
    {
        var freeze = new AccountFreezeInPlace(AccountFreezeId.Of(7), FreezeBlocks.Debits);
        AccountBalance Row(BusinessDate since) => AccountBalance.Of(Money.Of(100m, Nzd), 1, Money.Of(30m, Nzd), AccountState.Dormant, freeze, since);

        Assert.That(AccountBalance.OfANewAccount(Nzd, Opened).UnusedSince, Is.EqualTo(Opened), "a new account is unused since its opening");
        Assert.That(Row(Opened).UsedOn(Later), Is.EqualTo(Row(Later)));
        Assert.That(Row(Later).UsedOn(Later), Is.EqualTo(Row(Later)), "a second use on one date");
        Assert.That(() => Row(Later).UsedOn(Later.AddDays(-1)), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void An_account_that_is_made_open_is_unused_since_that_date_and_no_other_change_of_state_moves_it()
    {
        var dormant = AccountBalance.OfANewAccount(Nzd, Opened).InState(AccountState.Dormant, Later);

        Assert.That(dormant.UnusedSince, Is.EqualTo(Opened));
        Assert.That(dormant.InState(AccountState.Closed, Later).UnusedSince, Is.EqualTo(Opened));
        Assert.That(dormant.InState(AccountState.Open, Later), Is.EqualTo(AccountBalance.OfANewAccount(Nzd, Later)));
        Assert.That(() => dormant.InState(AccountState.Open, Opened.AddDays(-1)), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void A_state_can_be_left_for_each_other_one_but_closed_for_none()
    {
        var changes =
            from state in Enum.GetValues<AccountState>()
            from other in Enum.GetValues<AccountState>()
            where state.CanBecome(other)
            select (state.Word(), other.Word());

        Assert.That(changes, Is.EquivalentTo(new[] { ("open", "dormant"), ("open", "closed"), ("dormant", "open"), ("dormant", "closed") }));
    }

    [Test]
    public void Every_freeze_stops_money_that_leaves_and_only_one_of_all_activity_money_that_comes_in()
    {
        Assert.That((FreezeBlocks.Debits.StopsMoneyThatLeaves(), FreezeBlocks.Debits.StopsMoneyThatComesIn()), Is.EqualTo((true, false)));
        Assert.That((FreezeBlocks.AllActivity.StopsMoneyThatLeaves(), FreezeBlocks.AllActivity.StopsMoneyThatComesIn()), Is.EqualTo((true, true)));
    }

    [Test]
    public void Each_word_is_read_back_to_its_value_and_no_other_text_is_one()
    {
        foreach (var (word, state) in new[] { ("open", AccountState.Open), ("dormant", AccountState.Dormant), ("closed", AccountState.Closed) })
        {
            Assert.That((state.Word(), AccountStates.TryOf(word, out var read), read), Is.EqualTo((word, true, state)));
        }

        foreach (var (word, blocks) in new[] { ("debits", FreezeBlocks.Debits), ("allActivity", FreezeBlocks.AllActivity) })
        {
            Assert.That((blocks.Word(), FreezeBlocksWords.TryOf(word, out var read), read), Is.EqualTo((word, true, blocks)));
        }

        foreach (var text in new[] { null, string.Empty, "Closed", "frozen", "credits", "Debits" })
        {
            Assert.That((AccountStates.TryOf(text, out _), FreezeBlocksWords.TryOf(text, out _)), Is.EqualTo((false, false)), text);
        }
    }

    [Test]
    public void A_stated_reason_is_a_text_of_1_to_140_characters_on_one_line_kept_as_it_was_given()
    {
        foreach (var text in new[] { "x", new string('x', 140), " Order of the District Court, CIV-2026-085-113 ", string.Concat(Enumerable.Repeat("\U0001F3E6", 140)) })
        {
            Assert.That(StatedReason.TryOf(text, out var reason), Is.True, text);
            Assert.That(reason!.Value, Is.EqualTo(text));
        }

        foreach (var text in new[] { null, string.Empty, new string('x', 141), "one\ntwo", "\ud83c" })
        {
            Assert.That(StatedReason.TryOf(text, out _), Is.False);
        }
    }

    [Test]
    public void An_id_is_a_whole_number_from_1_in_digits()
    {
        Assert.That((HoldId.TryRead("17", out var hold), hold?.Value, hold?.ToString()), Is.EqualTo((true, 17L, "17")));
        Assert.That((AccountFreezeId.TryRead("17", out var freeze), freeze?.Value, freeze?.ToString()), Is.EqualTo((true, 17L, "17")));
        foreach (var text in new[] { null, string.Empty, "0", "-1", "+1", "017", " 17", "1.0", "99999999999999999999" })
        {
            Assert.That((HoldId.TryRead(text, out _), AccountFreezeId.TryRead(text, out _)), Is.EqualTo((false, false)), text);
        }
    }
}
