using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R17: the tax that is withheld from an interest payment that an operator asks for.</summary>
public sealed class WithholdingOffCycleTests : InterestFixture
{
    [Test]
    public async Task It_is_paid_with_its_tax_and_then_already_paid_with_the_same()
    {
        await Start();
        var account = await AccountOf(await CustomerWith(Given("49091850", 17.5m)), 1940.71m);
        await CloseUpTo(Day(10));

        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;

        var posting = (await PostingsOf(PostingKind.Tax)).SingleOrDefault();
        Assert.That(paid.Withholding, Is.EqualTo(new Withholding(Treatment.ChosenRate, TaxRate.Of(17.5m), NzdOf(0.31m), posting?.Id, TaxDataNumber.Of(1))));
        Assert.That((paid.Amount, paid.NetAmount, await Kept(account)), Is.EqualTo((NzdOf(1.75m), NzdOf(1.44m), 1942.15m)));
        Assert.That(
            (posting!.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy), Is.EqualTo(($"INT-TAX-2026-11-10-{await IdOf(account)}", Day(10), Day(10), "ana")));
        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That(Meter.Withheld(), Is.EquivalentTo(new Dictionary<string, long> { ["chosenRate"] = 1 }));
        Assert.That(OffCycleLog.Entries, Has.Count.EqualTo(1));
    }

    /// <summary>The second customer of the table "One interest payment and four customers, by hand", on the day after it.</summary>
    [Test]
    public async Task It_is_taxed_by_the_tax_data_of_the_moment_and_what_is_set_later_on_the_date_changes_nothing()
    {
        await Start();
        var customer = await CustomerWithNoTaxData();
        var account = await AccountOf(customer, 1940.71m);
        await CloseUpTo(Day(32));
        Assert.That(await SetTaxData(customer, Day(32), Given("136410132", 10.5m)), Is.InstanceOf<SetTaxDataOutcome.Set>());

        var paid = ((PayOffCycleOutcome.Paid)await PayOffCycle(account)).Payment;
        Assert.That(await SetTaxData(customer, Day(32), Given("136410132", 17.5m)), Is.InstanceOf<SetTaxDataOutcome.Set>());

        Assert.That((paid.AccruedInterest, paid.Amount), Is.EqualTo((Unrounded(0.194391m), NzdOf(0.19m))));
        Assert.That(
            await WithheldFrom(account), Is.EqualTo(new[] { ((int?)null, "noTaxNumber", (decimal?)45m, 2.62m), (1, "chosenRate", 10.5m, 0.02m) }), "the tax of 2026-12-01 stays as it was");
        Assert.That(await Kept(account), Is.EqualTo(1944.08m));
        Assert.That(await PayOffCycle(account), Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That((await TaxDataOf(customer))!.Records[0].Span, Is.EqualTo(new TaxDataSpan.ReplacedBy(TaxDataNumber.Of(2))));
    }

    [Test]
    public async Task A_customer_who_is_exempt_keeps_it_whole_and_a_product_with_no_tax_payable_gives_no_withholding()
    {
        await Start();
        var (exempt, ofPe2) = (await AccountOf(await CustomerWith(Given("49091850", exempt: true)), 1000m), await AccountOf(await CustomerWithNoTaxData(), 1000m, await ProductOfPe2()));
        await CloseUpTo(Day(2));

        var ofTheExempt = ((PayOffCycleOutcome.Paid)await PayOffCycle(exempt)).Payment;
        var ofTheOther = ((PayOffCycleOutcome.Paid)await PayOffCycle(ofPe2)).Payment;

        Assert.That(ofTheExempt.Withholding, Is.EqualTo(new Withholding(Treatment.Exempt, null, NzdOf(0m), null, TaxDataNumber.Of(1))));
        Assert.That((ofTheOther.Withholding, ofTheOther.NetAmount), Is.EqualTo(((Withholding?)null, NzdOf(0.10m))));
        Assert.That((await Kept(exempt), await Kept(ofPe2)), Is.EqualTo((1000.10m, 1000.10m)));
        Assert.That(await PostingsOf(PostingKind.Tax), Is.Empty);
    }

    [Test]
    public async Task An_account_is_paid_with_its_tax_emptied_and_closed()
    {
        await Start();
        var account = await AccountOf(await CustomerWithNoTaxData(), 1940.71m);
        await CloseUpTo(Day(10));
        await Debit(account, 1940.71m);
        Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(new StateChangeOutcome.AccruedInterest(Unrounded(1.746639m), NzdOf(1.75m))));

        Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());

        Assert.That(await Kept(account), Is.EqualTo(0.96m), "0.79 was withheld, at 45");
        await Debit(account, 0.96m);
        Assert.That(await AskFor(AccountState.Closed, account), Is.InstanceOf<StateChangeOutcome.Answered>());
    }

    /// <summary>Both have read that the account is not paid, and wait for the lock on it, when the test lets them go on.</summary>
    [Test]
    public async Task Of_two_at_once_one_pays_with_the_tax_and_the_other_finds_it_paid()
    {
        await Start();
        var account = await AccountOf(await CustomerWithNoTaxData(), 1000m);
        await CloseUpTo(Day(2));
        Task<PayOffCycleOutcome>[] both;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            both = [PayOffCycle(account), PayOffCycle(account)];
            await held.UntilWaiting(2, both);
        }

        var outcomes = await Task.WhenAll(both);

        var paid = outcomes.OfType<PayOffCycleOutcome.Paid>().Single().Payment;
        Assert.That(outcomes, Has.One.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That(await WithheldFrom(account), Is.EqualTo(new[] { ((int?)null, "noTaxNumber", (decimal?)45m, 0.05m) }));
        Assert.That(await Kept(account), Is.EqualTo(1000.05m));
    }

    /// <summary>
    /// Tax data is set between two requests that both read that the account is not paid, and wait for the lock on it. The lock is given in the order in which it was asked for, so the
    /// first pays. The second has read other tax data: the tax that it asks for is one that the first did not post, or another one.
    /// </summary>
    [TestCase(true, 0)]
    [TestCase(false, 0.31)]
    public async Task Of_two_at_once_with_tax_data_that_was_set_between_them_the_second_finds_it_paid(bool exemptAtFirst, decimal withheld)
    {
        await Start();
        var customer = await CustomerWith(Given("49091850", exemptAtFirst ? null : 17.5m, exemptAtFirst));
        var account = await AccountOf(customer, 1940.71m);
        await CloseUpTo(Day(10));
        Task<PayOffCycleOutcome> first, second;
        await using (var held = await HeldBalance.AsAPosting(Database, account))
        {
            first = PayOffCycle(account);
            await held.UntilWaiting(1, first);
            Assert.That(await SetTaxData(customer, Day(10), Given("49091850", 33m)), Is.InstanceOf<SetTaxDataOutcome.Set>());
            second = PayOffCycle(account);
            await held.UntilWaiting(2, first, second);
        }

        PayOffCycleOutcome? ofTheSecond = null;
        await Assert.ThatAsync(async () => ofTheSecond = await second, Throws.Nothing);

        var paid = ((PayOffCycleOutcome.Paid)await first).Payment;
        Assert.That(ofTheSecond, Is.EqualTo(new PayOffCycleOutcome.AlreadyPaid(paid)));
        Assert.That((paid.Withholding!.Tax, paid.Withholding.TaxData), Is.EqualTo((NzdOf(withheld), TaxDataNumber.Of(1))));
        Assert.That((await PostingsOf(PostingKind.Tax)).Count, Is.EqualTo(withheld == 0 ? 0 : 1), "nothing of the second run stays");
        Assert.That(await Kept(account), Is.EqualTo(1942.46m - withheld));
    }

    [Test]
    public async Task A_rule_that_takes_more_than_the_interest_is_a_fault_and_nothing_is_written()
    {
        TaxRule = new RuleOfATest(NzdOf(0.11m));
        await Start();
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Day(2));

        Assert.That(() => PayOffCycle(account), Throws.InvalidOperationException);

        Assert.That((await PaymentsOf(account)).Count, Is.Zero);
        Assert.That((await Kept(account), await AccruedOf(account)), Is.EqualTo((1000m, "0.10000000")));
    }
}
