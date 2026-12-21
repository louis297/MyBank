using MyBank.Backends.Port.Domain;
using MyBank.Primitives;
using static MyBank.Backends.Port.Tests.Values;

namespace MyBank.Backends.Port.Tests;

/// <summary>CH2 R18 to R23: a movement, an undoing, an unreadable item, and a page keep their own forms.</summary>
public class ItemAndPageTests
{
    [TestCase("0.00")]
    [TestCase("-1.00")]
    public void A_movement_not_above_zero_is_not_made(string amount)
    {
        var money = Money.Of(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Nzd);

        Assert.That(
            () => Movement.Of(Source("1"), Direction.Debit, money, Date, Date, MovementKind.Ordinary),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void A_movement_carries_what_it_was_given()
    {
        var booked = BusinessDate.Of(2026, 12, 6);
        var valued = BusinessDate.Of(2026, 12, 3);

        var movement = Movement.Of(Source("1"), Direction.Debit, Money.Of(38m, Nzd), booked, valued, MovementKind.Interest);

        Assert.That(movement.Source, Is.EqualTo(Source("1")));
        Assert.That(movement.Direction, Is.EqualTo(Direction.Debit));
        Assert.That(movement.Amount, Is.EqualTo(Money.Of(38m, Nzd)));
        Assert.That(movement.BookingDate, Is.EqualTo(booked));
        Assert.That(movement.ValueDate, Is.EqualTo(valued));
        Assert.That(movement.Kind, Is.EqualTo(MovementKind.Interest));
    }

    [Test]
    public void An_undoing_of_its_own_source_reference_is_not_made()
    {
        Assert.That(() => Undoing.Of(Source("1"), Source("1"), Date, Date), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void An_undoing_names_the_movement_it_undoes()
    {
        var undoing = Undoing.Of(Source("2"), Source("1"), Date, Date);

        Assert.That(undoing.Source, Is.EqualTo(Source("2")));
        Assert.That(undoing.Undoes, Is.EqualTo(Source("1")));
    }

    [Test]
    public void An_unreadable_item_may_have_no_source_reference()
    {
        Assert.That(new UnreadableItem("an amount of 1.005 NZD", null).Source, Is.Null);
        Assert.That(new UnreadableItem("the currency XXX", Source("7")).Source, Is.EqualTo(Source("7")));
    }

    [Test]
    public void A_page_of_200_items_is_made_and_one_of_201_is_not()
    {
        var items = Enumerable.Range(1, 201).Select(n => (ActivityItem)Credit(n.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        var position = IntakePosition.Of("p");

        Assert.That(ActivityPage.Of(items[..200], position, isLast: false, balance: null).Items, Has.Count.EqualTo(200));
        Assert.That(() => ActivityPage.Of(items, position, isLast: false, balance: null), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void The_balance_is_there_exactly_when_the_page_is_the_last()
    {
        var position = IntakePosition.Of("p");
        ActivityItem[] items = [Credit("1")];

        Assert.That(() => ActivityPage.Of(items, position, isLast: true, balance: null), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => ActivityPage.Of(items, position, isLast: false, balance: Money.Of(1m, Nzd)), Throws.InstanceOf<ArgumentException>());
        Assert.That(ActivityPage.Of(items, position, isLast: true, balance: Money.Of(1m, Nzd)).Balance, Is.EqualTo(Money.Of(1m, Nzd)));
    }

    [Test]
    public void The_position_is_none_only_on_a_last_page_with_no_item()
    {
        Assert.That(ActivityPage.Of([], null, isLast: true, balance: Money.Zero(Nzd)).Position, Is.Null);
        Assert.That(() => ActivityPage.Of([Credit("1")], null, isLast: true, balance: Money.Of(1m, Nzd)), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => ActivityPage.Of([], null, isLast: false, balance: null), Throws.InstanceOf<ArgumentException>());
    }
}
