using MyBank.Payments.Domain;

namespace MyBank.Payments.Tests;

/// <summary>CH11 R7: the round, on pieces of work that are numbered in their order, with a place that is a number too.</summary>
public sealed class RoundTests
{
    [Test]
    public void With_no_place_a_tick_begins_at_the_start() => Assert.That(Taken(of: 250, place: null), Is.EqualTo(From(1, to: 100)));

    [TestCase(100, 101, 200)]
    [TestCase(150, 151, 250)]
    public void A_tick_goes_on_after_the_place(int place, int from, int to) => Assert.That(Taken(of: 250, place), Is.EqualTo(From(from, to)));

    [Test]
    public void A_tick_that_reaches_the_end_goes_on_from_the_start() =>
        Assert.That(Taken(of: 250, place: 200), Is.EqualTo(From(201, to: 250).Concat(From(1, to: 50))));

    [Test]
    public void A_place_at_the_end_brings_the_tick_to_the_start() => Assert.That(Taken(of: 250, place: 250), Is.EqualTo(From(1, to: 100)));

    [Test]
    public void Fewer_than_a_tick_takes_are_each_taken_once() =>
        Assert.That(Taken(of: 40, place: 25), Is.EqualTo(From(26, to: 40).Concat(From(1, to: 25))));

    [Test]
    public void The_place_need_not_be_among_the_work_any_more() => Assert.That(Taken(of: 250, place: 10.5), Is.EqualTo(From(11, to: 110)));

    [Test]
    public void Of_nothing_nothing_is_taken_up([Values(null, 7.0)] double? place) => Assert.That(Taken(of: 0, place), Is.Empty);

    [Test]
    public void A_piece_that_was_read_on_both_sides_of_the_place_is_taken_up_once() => Assert.That(Of([3, 4], [1, 2, 3]), Is.EqualTo(new[] { 3, 4, 1, 2 }));

    /// <summary>What a tick of 100 takes of so many pieces of work, from a place on.</summary>
    private static IReadOnlyList<int> Taken(int of, double? place)
    {
        var work = From(1, to: of).ToList();
        return Of([.. work.Where(piece => place is null || piece > place)], [.. work.Where(piece => piece <= place)]);
    }

    private static IReadOnlyList<int> Of(int[] after, int[] upToThePlace)
    {
        IReadOnlyList<int> taken = [];
        Assert.That(() => taken = Round.Of(after, upToThePlace, most: 100), Throws.Nothing);
        return taken;
    }

    private static IEnumerable<int> From(int from, int to) => Enumerable.Range(from, to - from + 1);
}
