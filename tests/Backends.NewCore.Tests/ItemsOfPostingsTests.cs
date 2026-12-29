using MyBank.Backends.NewCore.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R9 to R13: what the postings of the core are as the activity of an account, seen through the port.</summary>
public sealed class ItemsOfPostingsTests : AdapterFixture
{
    private static Movement Ordinary(Posting posting, int place, Direction direction, decimal amount) =>
        Movement.Of(Source(posting, place), direction, NzdOf(amount), posting.BookingDate, posting.ValueDate, MovementKind.Ordinary);

    [Test]
    public async Task A_credit_a_debit_and_each_side_of_a_transfer_are_ordinary_movements()
    {
        await OnTheSharedDatabase();
        var (cash, first, second) = (await Cash(), await NewAccount(), await NewAccount());
        var credit = await Posted(Credit(first, NzdOf(500m), cash, narrative: "Paid in"));
        var debit = await Posted(Debit(first, NzdOf(20.5m), cash));
        var transfer = await Posted(Transfer(first, second, NzdOf(200m)));

        Assert.That(await ItemsOf(first), Is.EqualTo(new[]
        {
            Ordinary(credit, 2, Direction.Credit, 500m), Ordinary(debit, 1, Direction.Debit, 20.5m), Ordinary(transfer, 1, Direction.Debit, 200m),
        }));
        Assert.That(await ItemsOf(second), Is.EqualTo(new[] { Ordinary(transfer, 2, Direction.Credit, 200m) }));
    }

    [Test]
    public async Task A_back_dated_credit_is_a_movement_at_the_end_with_the_business_date_and_its_earlier_value_date()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await NewAccount());
        await Posted(Credit(account, NzdOf(10m), cash));
        await OnDay(4);
        await Posted(Credit(account, NzdOf(1m), cash));

        await Posted(Credit(account, NzdOf(2m), cash, valueDate: Day(2)));

        var items = (await ItemsOf(account)).Cast<Movement>().ToList();
        Assert.That(
            items.Select(item => (item.Amount.Amount, item.BookingDate, item.ValueDate)),
            Is.EqualTo(new[] { (10m, Day(1), Day(1)), (1m, Day(4), Day(4)), (2m, Day(4), Day(2)) }));
    }

    [Test]
    public async Task An_interest_payment_and_its_tax_are_two_movements_of_their_kinds()
    {
        await InFastForwardFrom(BusinessDate.Of(2027, 3, 30));
        var product = await Database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(36.5m))]), clock: Clock);
        var account = await Database.OpenAccount(product, await Database.OpenCustomerWithNoTaxData(clock: Clock), Clock);
        await Posted(Credit(account, NzdOf(1000m), await Cash()));
        await OnDate(BusinessDate.Of(2027, 4, 2));

        var items = (await ItemsOf(account)).Cast<Movement>().ToList();

        var first = BusinessDate.Of(2027, 4, 1);
        Assert.That(
            items.Skip(1).Select(item => (item.Kind, item.Direction, item.Amount, item.BookingDate, item.ValueDate)),
            Is.EqualTo(new[]
            {
                (MovementKind.Interest, Direction.Credit, NzdOf(2.00m), first, first),
                (MovementKind.Tax, Direction.Debit, NzdOf(0.90m), first, first),
            }));
        Assert.That((await PageOf(account)).Balance, Is.EqualTo(NzdOf(1001.10m)));
    }

    [Test]
    public async Task A_reversal_is_an_undoing_that_names_the_movement_of_the_same_account()
    {
        await InFastForward();
        var (cash, first, second) = (await Cash(), await NewAccount(), await NewAccount());
        var credit = await Posted(Credit(first, NzdOf(500m), cash));
        var debit = await Posted(Debit(first, NzdOf(20m), cash));
        var transfer = await Posted(Transfer(first, second, NzdOf(200m)));
        await OnDay(2);

        var reversals = new List<Posting>();
        foreach (var posting in new[] { credit, debit, transfer })
        {
            reversals.Add(await Posted(Reverse(posting.Id)));
        }

        var ofFirst = await ItemsOf(first);
        Assert.That(ofFirst.Skip(3), Is.EqualTo(new[]
        {
            Undoing.Of(Source(reversals[0], 2), Source(credit, 2), Day(2), Day(1)),
            Undoing.Of(Source(reversals[1], 1), Source(debit, 1), Day(2), Day(1)),
            Undoing.Of(Source(reversals[2], 1), Source(transfer, 1), Day(2), Day(1)),
        }));
        var ofSecond = await ItemsOf(second);
        Assert.That(ofSecond.Skip(1), Is.EqualTo(new[] { Undoing.Of(Source(reversals[2], 2), Source(transfer, 2), Day(2), Day(1)) }));

        // Each undoing names a movement of its own account, and no two items of one account have the same source reference.
        foreach (var items in new[] { ofFirst, ofSecond })
        {
            Assert.That(items.Select(item => item.Source), Is.Unique);
            Assert.That(items.OfType<Undoing>().Select(item => item.Undoes), Is.SubsetOf(items.OfType<Movement>().Select(item => item.Source)));
        }
    }

    [Test]
    public async Task What_makes_no_posting_line_for_the_account_is_no_item()
    {
        await InFastForward();
        var product = await Database.OpenProduct(Nzd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of([Tier.Of(Money.Zero(Nzd), AnnualRate.Of(36.5m))]), clock: Clock);
        var account = await Database.OpenAccountWith(NzdOf(1000m), product, clock: Clock);
        var before = await ItemsOf(account);

        await Released(ReleaseHold(await Placed(PlaceHold(account, NzdOf(1m)))));
        await Placed(PlaceHold(account, NzdOf(2m)));
        await Lifted(LiftFreeze(await Placed(PlaceFreeze(account, FreezeBlocks.AllActivity))));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(account, AccountState.Dormant));
        await OnDay(3);

        Assert.That(before, Has.Count.EqualTo(1));
        Assert.That(await ItemsOf(account), Is.EqualTo(before));
        Assert.That((await PageOf(account)).Balance, Is.EqualTo(NzdOf(1000m)), "accrued interest is in no balance");
    }
}
