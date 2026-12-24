using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL5 R20: the read of the holds of an account.</summary>
public sealed class AccountHoldsReadingTests : RestraintFixture
{
    private Task<AccountWithHolds?> Read(AccountNumber account, TimeSpan? lockTimeout = null) =>
        new AccountHoldsReading(Transactions(lockTimeout)).Read(account, CancellationToken.None);

    [Test]
    public async Task An_account_with_no_hold_is_read_with_none()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));

        var read = (await Read(account))!;

        Assert.That((read.Number, read.Currency, read.Balance), Is.EqualTo((account, Nzd, Holds(NzdOf(100m), 1))));
        Assert.That(read.Holds, Is.Empty);
    }

    [Test]
    public async Task The_holds_in_place_are_read_in_the_order_in_which_they_were_placed_and_add_up_to_the_amount_on_hold()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var first = await Placed(PlaceHold(account, NzdOf(10m), reason: "The first"));
        var second = await Placed(PlaceHold(account, NzdOf(20m)));
        var third = await Placed(PlaceHold(account, NzdOf(30m), reason: "The third", askedBy: "ana"));
        await Released(ReleaseHold(second));

        var read = (await Read(account))!;

        Assert.That(read.Holds, Is.EqualTo(new[]
        {
            new HoldInPlace(first, NzdOf(10m), StatedReason.Of("The first"), Today, "local", Afternoon),
            new HoldInPlace(third, NzdOf(30m), StatedReason.Of("The third"), Today, "ana", Afternoon),
        }));
        Assert.That((read.Balance.OnHold, read.Balance.Available), Is.EqualTo((NzdOf(40m), NzdOf(60m))));
        Assert.That(read.Balance, Is.EqualTo((await ReadAccount(account))?.Balance));
    }

    [Test]
    public async Task The_holds_and_the_amount_on_hold_are_of_one_moment()
    {
        await OnTheSharedDatabase();
        var account = await AccountWith(NzdOf(100m));
        var business = Task.Run(async () =>
        {
            for (var n = 0; n < 50; n++)
            {
                await Released(ReleaseHold(await Placed(PlaceHold(account, NzdOf(1m), lockTimeout: Patient)), lockTimeout: Patient));
            }
        });

        var reads = 0;
        while (!business.IsCompleted || reads == 0)
        {
            var read = (await Read(account))!;
            Assert.That(read.Holds.Aggregate(NzdOf(0m), (sum, hold) => sum + hold.Money), Is.EqualTo(read.Balance.OnHold));
            reads++;
        }

        await business;
    }

    [Test]
    public async Task An_account_that_nobody_has_is_not_there()
    {
        await OnTheSharedDatabase();

        Assert.That(await Read(AccountNumber.Of($"{(await NewAccount()).Value[..^3]}001")), Is.Null);
    }

    [Test]
    public async Task A_closed_account_is_read_with_no_hold()
    {
        await OnTheSharedDatabase();
        var (account, _) = await ClosedAccount(await Cash());

        var read = (await Read(account))!;

        Assert.That((read.Balance.State, read.Balance.OnHold, read.Holds.Count), Is.EqualTo((AccountState.Closed, NzdOf(0m), 0)));
    }

    [Test]
    public async Task The_holds_are_read_while_the_core_takes_no_business()
    {
        await InFastForward();
        var account = await AccountWithHold(100m, 60m);
        await StartAlone();

        Assert.That((await Read(account))?.Holds.Single().Money, Is.EqualTo(NzdOf(60m)));
        Assert.That((await ReadAccount(account))?.Balance.OnHold, Is.EqualTo(NzdOf(60m)));
    }

    [Test]
    public async Task The_read_does_not_wait_for_a_hold_in_flight()
    {
        await OnTheSharedDatabase();
        var account = await AccountWithHold(100m, 10m);
        Task<Restraints.PlaceHoldOutcome> hold;
        await using (var held = await HeldBalance.AfterThePosting(Database, account))
        {
            hold = PlaceHold(account, NzdOf(60m), lockTimeout: Patient);
            await held.UntilWaiting(1, hold);

            Assert.That((await Read(account, Brief))?.Balance.OnHold, Is.EqualTo(NzdOf(10m)));
        }

        await Placed(hold);
    }
}
