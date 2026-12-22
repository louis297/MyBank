using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R22: a position whose entry is no longer at its place is answered with the account's journal from its start.</summary>
public sealed class PositionThatNoLongerHoldsTests : AdapterFixture
{
    [Test]
    public async Task An_entry_that_shows_late_brings_the_journal_from_its_start_once()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);
        var late = bank.Account.Deposit(2m, heldBack: true);
        bank.Account.Deposit(3m);
        var before = await bank.Page();
        Assert.That((Bank.Ids(before), before.Position!.Text), Is.EqualTo((new[] { "S1", "S3" }, "1:2:3")));

        bank.Account.LetGo(late);
        var page = await bank.OnePage(before.Position);

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "S2", "S3" }));
        Assert.That((page.Position!.Text, page.IsLast, page.Balance), Is.EqualTo(("1:3:3", true, Nzd(6m))));
        Assert.That(Warnings, Has.Count.EqualTo(1));
        Assert.That(Warnings[0], Does.Contain(Number).And.Contain("1:2:3").And.Contain("2"));
        AssertClean(Warnings[0]);

        Assert.That((await bank.Page(page.Position)).Items, Is.Empty);
        Assert.That(Warnings, Has.Count.EqualTo(1), "the next call is given an ordinary position");
    }

    [Test]
    public async Task A_journal_that_is_shorter_than_the_position_is_given_from_its_start()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);

        var page = await bank.OnePage(IntakePosition.Of("1:65:2994"));

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1" }));
        Assert.That((page.Position!.Text, page.IsLast, page.Balance), Is.EqualTo(("1:1:1", true, Nzd(1m))));
        Assert.That(Warnings, Has.Count.EqualTo(1));
        Assert.That(Warnings[0], Does.Contain(Number).And.Contain("1:65:2994"));
    }

    [Test]
    public async Task A_journal_that_is_empty_after_a_position_is_unreachable()
    {
        var bank = await OpenBank();

        // The port has no page without a position after a position (CH2 R18): the feed is behind, and a person sees why.
        Assert.That(await bank.Unreachable(IntakePosition.Of("1:65:2994")), Does.Contain("1:65:2994").And.Contain("empty"));
    }

    [Test]
    public async Task A_longer_journal_is_given_in_pages_from_its_start()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);
        var late = bank.Account.Deposit(1m, heldBack: true);
        for (var n = 0; n < 298; n++)
        {
            bank.Account.Deposit(1m);
        }

        var first = await bank.OnePage();
        var second = await bank.OnePage(first.Position);
        bank.Account.LetGo(late);

        var again = await bank.OnePage(second.Position);
        var rest = await bank.OnePage(again.Position);

        Assert.That((again.Items.Count, again.IsLast, again.Position!.Text), Is.EqualTo((200, false, "1:200:200")));
        Assert.That((rest.Items.Count, rest.IsLast, rest.Position!.Text, rest.Balance), Is.EqualTo((100, true, "1:300:300", Nzd(300m))));
    }

    [TestCase(true, Description = "With an entry in the page.")]
    [TestCase(false, Description = "With nothing in the page.")]
    public async Task An_entry_that_shows_late_just_before_the_second_look_brings_the_journal_from_its_start(bool withAnEntry)
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);
        var late = bank.Account.Deposit(2m, heldBack: true);
        bank.Account.Deposit(3m);
        bank.StandIn.Before(Bank.IsLook, () => bank.Account.LetGo(late));

        var page = await bank.OnePage(IntakePosition.Of(withAnEntry ? "1:1:1" : "1:2:3"));

        Assert.That(Bank.Ids(page), Is.EqualTo(new[] { "S1", "S2", "S3" }));
        Assert.That((page.Position!.Text, page.IsLast, page.Balance), Is.EqualTo(("1:3:3", true, Nzd(6m))));
        Assert.That(Warnings, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_journal_that_changes_below_at_every_look_is_unreachable_and_not_read_for_ever()
    {
        var bank = await OpenBank();
        bank.Account.Deposit(1m);
        for (var n = 0; n < 10; n++)
        {
            bank.StandIn.AnswerNextWith(200, "{\"pageItems\":[{\"id\":99}]}", Bank.IsLook);
        }

        Assert.That(await bank.Unreachable(IntakePosition.Of("1:1:1")), Does.Contain("did not hold still"));
        Assert.That(bank.StandIn.Requests.Count(Bank.IsLook), Is.EqualTo(3));
    }

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));
}
