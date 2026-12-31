using MyBank.Backends.NewCore.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG3 R28: the activity of an account that was taken on begins with its opening posting.</summary>
public sealed class ActivityOfAnAccountTakenOnTests : AdapterFixture
{
    [Test]
    public async Task It_begins_with_one_ordinary_movement_of_the_whole_balance_and_a_read_after_it_gives_what_came_since()
    {
        await InFastForward();
        var (cash, account) = (await Cash(), await TakenOn(1250m, NzdOf(100m), FreezeBlocks.Debits));

        var page = await PageOf(account);

        var opening = (Movement)page.Items.Single();
        Assert.That(
            (opening.Direction, opening.Amount, opening.BookingDate, opening.ValueDate, opening.Kind, opening.BookingReference),
            Is.EqualTo((Direction.Credit, NzdOf(1250m), Day(1), Day(1), MovementKind.Ordinary, (BookingReference?)null)));
        Assert.That(opening.Source.Id, Does.EndWith(".2"), "the credit is the second line of its posting");
        Assert.That((page.Position!.Text, page.IsLast, page.Balance), Is.EqualTo(("1:1", true, NzdOf(1250m))));

        var credit = await Posted(Credit(account, NzdOf(10m), cash));
        var next = await PageOf(account, "1:1");
        Assert.That(next.Items, Is.EqualTo(new[] { Movement.Of(Source(credit, 2), Direction.Credit, NzdOf(10m), Day(1), Day(1), MovementKind.Ordinary) }));
        Assert.That((next.Position!.Text, next.Balance), Is.EqualTo(("1:2", NzdOf(1260m))));
    }

    [Test]
    public async Task One_that_brought_nothing_but_a_freeze_has_no_activity()
    {
        await InFastForward();
        var account = await TakenOn(0m, null, FreezeBlocks.AllActivity);

        var page = await PageOf(account);

        Assert.That(page.Items, Is.Empty);
        Assert.That((page.Position, page.IsLast, page.Balance), Is.EqualTo(((IntakePosition?)null, true, NzdOf(0m))));
    }

    /// <summary>Takes an account on that brings this balance, an account freeze, and a hold when one is given.</summary>
    private async Task<AccountNumber> TakenOn(decimal balance, Money? hold, FreezeBlocks blocks) => await Database.TakeOnAccount(
        new AccountToTakeOn
        {
            Number = TakingOnFixtures.NumberKeptElsewhere(1),
            Customer = await Database.TakeOnCustomer("C000001", clock: Clock),
            Product = await Database.OpenProduct(Nzd, clock: Clock),
            FirstOpenedOn = BusinessDate.Of(2025, 3, 22),
            UnusedSince = Day(0),
            Balance = NzdOf(balance),
            Holds = hold is null ? [] : [new HoldToTakeOn(hold, StatedReason.Of("Card payment"))],
            Freeze = new AccountFreezeToTakeOn(blocks, StatedReason.Of("Court order")),
        },
        clock: Clock);
}
