using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Plans;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R17 and R18: what the new core is asked for each step of a run from 2026-12-06 to 2027-01-04, and which accounts leave it.</summary>
public sealed class BusinessOfARunTests
{
    private const string One = "99-0001-0000037-000";
    private const string Two = "99-0001-0000045-000";
    private const string NotTakenOn = "99-0001-0000053-000";

    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly AccountNumber OneNumber = AccountNumber.Of(One);

    /// <summary>The business of some steps, each written as the line of a plan, for the two accounts that were taken on.</summary>
    private static BusinessOfARun Of(params string[] lines) => BusinessOfARun.Of(
        [OneNumber, AccountNumber.Of(Two)],
        new PlansOfARun(
            DatesOfARun.Of(BusinessDate.Of(2026, 12, 5), BusinessDate.Of(2027, 1, 4)),
            [.. lines.Select(line => StepLine.Read(line, NewZealandAccountNumberRule.OfTheNewCore) ?? throw new AssertionException($"{line} is no line of a plan"))]));

    private static AskedOfTheCore AskedFor(string line) => Of(line).Steps.Single().Asked;

    private static AskedOfTheCore Nothing(WhyNothing why) => new AskedOfTheCore.Nothing(why);

    private static GeneratorReference Reference(string text) => GeneratorReference.TryOf(text, out var reference) ? reference : throw new AssertionException($"{text} is no generator reference");

    private static IEnumerable<string> Left(BusinessOfARun business) => business.Left.Select(its => $"{its.Rule} {its.Account} {its.Step.Reference}");

    // ---- R17: what is asked ----

    [Test]
    public void A_deposit_is_a_credit_and_a_withdrawal_a_debit()
    {
        Assert.That(AskedFor($"GEN-20261206-00001 deposit {One} 10.50 NZD"), Is.EqualTo(new AskedOfTheCore.Credit(OneNumber, Money.Of(10.50m, Nzd), null)));
        Assert.That(AskedFor($"GEN-20261206-00001 withdrawal {One} 3.00 NZD"), Is.EqualTo(new AskedOfTheCore.Debit(OneNumber, Money.Of(3m, Nzd), null)));
    }

    [Test]
    public void A_dated_step_carries_its_own_date_as_its_value_date()
    {
        Assert.That(AskedFor($"GEN-20261220-00001 deposit {One} 10.50 NZD dated 2026-12-10"), Is.EqualTo(new AskedOfTheCore.Credit(OneNumber, Money.Of(10.50m, Nzd), BusinessDate.Of(2026, 12, 10))));
        Assert.That(AskedFor($"GEN-20261220-00001 withdrawal {One} 3.00 NZD dated 2026-12-06"), Is.EqualTo(new AskedOfTheCore.Debit(OneNumber, Money.Of(3m, Nzd), BusinessDate.Of(2026, 12, 6))));
    }

    [Test]
    public void A_hold_is_placed_and_a_release_names_its_hold()
    {
        Assert.That(AskedFor($"GEN-20261206-00001 hold {One} 3.00 NZD"), Is.EqualTo(new AskedOfTheCore.PlaceHold(OneNumber, Money.Of(3m, Nzd))));
        Assert.That(AskedFor($"GEN-20261206-00001 release {One} GEN-20261202-00008"), Is.EqualTo(new AskedOfTheCore.ReleaseHold(OneNumber, Reference("GEN-20261202-00008"))));
    }

    [Test]
    public void A_block_for_debits_is_a_freeze_on_debits_and_any_other_one_on_all_activity()
    {
        Assert.That(AskedFor($"GEN-20261206-00001 block {One} debits"), Is.EqualTo(new AskedOfTheCore.Freeze(OneNumber, FreezeBlocks.Debits)));
        Assert.That(AskedFor($"GEN-20261206-00001 block {One} credits"), Is.EqualTo(new AskedOfTheCore.Freeze(OneNumber, FreezeBlocks.AllActivity)));
        Assert.That(AskedFor($"GEN-20261206-00001 block {One} all"), Is.EqualTo(new AskedOfTheCore.Freeze(OneNumber, FreezeBlocks.AllActivity)));
    }

    /// <summary>A hold is no use, a dated step is one on the date on which it is booked, and so is one that is undone. A step that is asked nothing is none.</summary>
    [Test]
    public void An_account_is_used_on_the_dates_on_which_money_comes_or_goes()
    {
        var business = Of(
            $"GEN-20261206-00001 hold {One} 3.00 NZD", $"GEN-20261207-00001 deposit {One} 10.50 NZD", $"GEN-20261207-00002 withdrawal {One} 1.00 NZD",
            $"GEN-20261208-00001 deposit {Two} 1.00 NZD", $"GEN-20261209-00001 undo {One} GEN-20261207-00001", $"GEN-20261212-00001 deposit {One} 1.00 NZD dated 2026-12-08",
            $"GEN-20261213-00001 undo {Two} GEN-20261203-00001", $"GEN-20261214-00001 deposit {Two} 1.00 NZD");

        Assert.That(business.UsesOf(OneNumber), Is.EqualTo(new[] { BusinessDate.Of(2026, 12, 7), BusinessDate.Of(2026, 12, 12) }));
        Assert.That(business.UsesOf(AccountNumber.Of(Two)), Is.EqualTo(new[] { BusinessDate.Of(2026, 12, 8) }));
        Assert.That(business.UsesOf(AccountNumber.Of(NotTakenOn)), Is.Empty);
    }

    [Test]
    public void What_comes_and_goes_has_a_sign_and_a_value_date_and_what_is_undone_is_left_out()
    {
        var business = Of(
            $"GEN-20261207-00001 deposit {One} 10.50 NZD", $"GEN-20261207-00002 withdrawal {One} 1.00 NZD", $"GEN-20261207-00003 deposit {Two} 9.00 NZD",
            $"GEN-20261209-00001 undo {One} GEN-20261207-00001", $"GEN-20261212-00001 deposit {One} 2.25 NZD dated 2026-12-08");

        Assert.That(
            business.MovementsOf(OneNumber),
            Is.EqualTo(new[] { new MovementOfARun(BusinessDate.Of(2026, 12, 7), -1.00m), new MovementOfARun(BusinessDate.Of(2026, 12, 8), 2.25m) }));
        Assert.That(business.MovementsOf(AccountNumber.Of(NotTakenOn)), Is.Empty);
    }

    [Test]
    public void A_close_changes_the_state_and_the_account_stays_in_the_run()
    {
        var business = Of($"GEN-20261206-00001 close {One}");

        Assert.That(business.Steps.Single().Asked, Is.EqualTo(new AskedOfTheCore.Close(OneNumber)));
        Assert.That(business.Left, Is.Empty);
    }

    [TestCase("open-customer C000389 person David White")]
    [TestCase("tax-number C000389 19615847")]
    [TestCase("change-rate SNZD 4.38")]
    public void A_step_that_names_no_account_is_asked_nothing(string words) => Assert.That(AskedFor($"GEN-20261206-00001 {words}"), Is.EqualTo(Nothing(WhyNothing.NoAccount)));

    [Test]
    public void A_step_on_an_account_that_was_not_taken_on_is_asked_nothing_and_the_account_is_counted_once()
    {
        var business = Of(
            $"GEN-20261206-00001 open-account {NotTakenOn} C000389 SNZD",
            $"GEN-20261206-00002 deposit {NotTakenOn} 10.00 NZD",
            $"GEN-20261206-00003 deposit {One} 10.00 NZD",
            $"GEN-20261220-00001 undo {NotTakenOn} GEN-20261206-00002",
            $"GEN-20261221-00001 close-paid {NotTakenOn}",
            $"GEN-20270101-00001 post-interest {NotTakenOn}",
            "GEN-20270102-00001 apply-account 99-0001-0000061-000 C000389 SNZD");

        Assert.That(business.Steps.Select(its => its.Asked).Where(asked => asked is AskedOfTheCore.Nothing), Is.EqualTo(Enumerable.Repeat(Nothing(WhyNothing.NotTakenOn), 6)));
        Assert.That(business.Steps[2].Asked, Is.InstanceOf<AskedOfTheCore.Credit>());
        Assert.That(business.NotTakenOn.Select(number => number.Value), Is.EqualTo(new[] { NotTakenOn, "99-0001-0000061-000" }));
        Assert.That(business.Left, Is.Empty, "no rule names an account that was never in the run");
    }

    [Test]
    public void Interest_that_Fineract_is_asked_to_post_is_no_business_of_the_new_core() =>
        Assert.That(AskedFor($"GEN-20270101-00001 post-interest {One}"), Is.EqualTo(Nothing(WhyNothing.NoBusiness)));

    // ---- R18, AD1: history that is written anew ----

    [Test]
    public void An_undo_of_a_transaction_that_no_plan_of_the_run_holds_takes_its_account_out_from_there_on()
    {
        var business = Of(
            $"GEN-20261206-00001 deposit {Two} 1.00 NZD",
            $"GEN-20261206-00002 undo {One} GEN-20261203-00087",
            $"GEN-20261209-00001 deposit {One} 1.00 NZD",
            $"GEN-20261209-00002 deposit {Two} 1.00 NZD");

        Assert.That(Left(business), Is.EqualTo(new[] { $"AD1 {One} GEN-20261206-00002" }));
        Assert.That(business.Steps[1].Asked, Is.EqualTo(Nothing(WhyNothing.LeftTheRun)));
        Assert.That(business.Steps[2].Asked, Is.EqualTo(Nothing(WhyNothing.LeftTheRun)));
        Assert.That(business.Steps[3].Asked, Is.InstanceOf<AskedOfTheCore.Credit>(), "the other account stays");
    }

    [TestCase("GEN-20261220-00001", "2026-11-28", TestName = "{m}(before the month and the run)")]
    [TestCase("GEN-20261220-00001", "2026-12-05", TestName = "{m}(the day before the first date)")]
    [TestCase("GEN-20270102-00001", "2026-12-31", TestName = "{m}(before the month of its booking)")]
    public void A_step_dated_before_the_run_or_before_the_month_in_which_it_is_booked_takes_its_account_out(string reference, string dated)
    {
        var business = Of($"{reference} deposit {One} 1.00 NZD dated {dated}", $"GEN-20270103-00001 deposit {One} 1.00 NZD");

        Assert.That(Left(business), Is.EqualTo(new[] { $"AD1 {One} {reference}" }));
        Assert.That(business.Steps.Select(its => its.Asked), Is.All.EqualTo(Nothing(WhyNothing.LeftTheRun)));
    }

    [Test]
    public void An_undo_of_a_step_of_the_run_and_of_the_month_is_a_reversal_and_the_account_stays()
    {
        var business = Of(
            $"GEN-20261209-00001 deposit {One} 5.00 NZD",
            $"GEN-20261213-00001 undo {One} GEN-20261209-00001",
            $"GEN-20261214-00001 deposit {One} 1.00 NZD");

        Assert.That(business.Steps[1].Asked, Is.EqualTo(new AskedOfTheCore.Reverse(Reference("GEN-20261209-00001"))));
        Assert.That(business.Steps[2].Asked, Is.InstanceOf<AskedOfTheCore.Credit>());
        Assert.That(business.Left, Is.Empty);
    }

    [Test]
    public void An_undo_in_the_next_month_takes_the_account_out()
    {
        var business = Of($"GEN-20261230-00001 deposit {One} 5.00 NZD", $"GEN-20270102-00001 undo {One} GEN-20261230-00001");

        Assert.That(business.Steps[0].Asked, Is.InstanceOf<AskedOfTheCore.Credit>(), "the account was in the run then");
        Assert.That(Left(business), Is.EqualTo(new[] { $"AD1 {One} GEN-20270102-00001" }));
    }

    /// <summary>Booked on 2027-01-02 and dated in December, the deposit is the step that takes the account out. An undo on the same date of one that is dated in the month does not.</summary>
    [Test]
    public void An_undo_of_a_dated_deposit_is_judged_by_the_date_of_the_deposit()
    {
        Assert.That(Left(Of($"GEN-20261220-00001 deposit {One} 5.00 NZD dated 2026-12-10", $"GEN-20261221-00001 undo {One} GEN-20261220-00001")), Is.Empty);
        Assert.That(
            Of($"GEN-20270103-00001 deposit {One} 5.00 NZD dated 2027-01-02", $"GEN-20270104-00001 undo {One} GEN-20270103-00001").Steps[1].Asked,
            Is.EqualTo(new AskedOfTheCore.Reverse(Reference("GEN-20270103-00001"))));
    }

    // ---- R18, AD2: paid out and closed ----

    [Test]
    public void A_close_paid_is_carried_out_and_the_account_has_left_after_it()
    {
        var business = Of(
            $"GEN-20261212-00001 deposit {One} 5.00 NZD",
            $"GEN-20261215-00001 close-paid {One}",
            $"GEN-20270101-00001 post-interest {One}");

        Assert.That(business.Steps[1].Asked, Is.EqualTo(new AskedOfTheCore.PayOutAndClose(OneNumber)));
        Assert.That(business.Steps[2].Asked, Is.EqualTo(Nothing(WhyNothing.LeftTheRun)));
        Assert.That(Left(business), Is.EqualTo(new[] { $"AD2 {One} GEN-20261215-00001" }));
    }

    [Test]
    public void An_account_leaves_once_at_the_first_step_that_a_rule_names()
    {
        var business = Of(
            $"GEN-20261206-00001 undo {Two} GEN-20261203-00087",
            $"GEN-20261215-00001 close-paid {Two}",
            $"GEN-20261216-00001 deposit {One} 5.00 NZD dated 2026-12-01");

        Assert.That(Left(business), Is.EqualTo(new[] { $"AD1 {One} GEN-20261216-00001", $"AD1 {Two} GEN-20261206-00001" }), "in the order of the account numbers");
        Assert.That(business.Steps[1].Asked, Is.EqualTo(Nothing(WhyNothing.LeftTheRun)));
    }

    [Test]
    public void The_steps_of_a_date_are_given_in_their_order()
    {
        var business = Of($"GEN-20261206-00001 deposit {One} 1.00 NZD", $"GEN-20261207-00001 deposit {One} 2.00 NZD", $"GEN-20261207-00002 close {Two}");

        Assert.That(business.Of(BusinessDate.Of(2026, 12, 7)).Select(its => its.Step.Reference.ToString()), Is.EqualTo(new[] { "GEN-20261207-00001", "GEN-20261207-00002" }));
        Assert.That(business.Of(BusinessDate.Of(2026, 12, 8)), Is.Empty);
        Assert.That(business.Dates.PaymentDate, Is.EqualTo(BusinessDate.Of(2027, 1, 1)));
    }
}
