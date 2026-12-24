using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R19: the generator of the random business.</summary>
public sealed class SeededDrawsTests
{
    private static List<int> Thousand(ulong seed)
    {
        var draws = new SeededDraws(seed);
        return [.. Enumerable.Range(0, 1000).Select(_ => draws.Between(1, 1_000_000))];
    }

    [Test]
    public void One_seed_gives_the_same_draws_and_another_seed_gives_others()
    {
        var (one, same, other) = (Thousand(17), Thousand(17), Thousand(18));

        Assert.That(same, Is.EqualTo(one));
        Assert.That(other, Is.Not.EqualTo(one));
    }

    [Test]
    public void A_draw_is_between_the_two_numbers_and_each_of_them_comes()
    {
        var draws = new SeededDraws(17);

        var drawn = Enumerable.Range(0, 10_000).Select(_ => draws.Between(1, 4)).ToList();

        Assert.That(drawn, Has.All.InRange(1, 4));
        Assert.That(drawn.Distinct(), Is.EquivalentTo(new[] { 1, 2, 3, 4 }));
        Assert.That(draws.Between(7, 7), Is.EqualTo(7));
        Assert.That(draws.Between(int.MinValue, int.MaxValue), Is.InRange(int.MinValue, int.MaxValue));
        Assert.That(() => draws.Between(4, 1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void One_of_a_list_is_drawn_and_each_of_them_comes()
    {
        var draws = new SeededDraws(17);

        Assert.That(Enumerable.Range(0, 100).Select(_ => draws.Of(["a", "b", "c"])).Distinct(), Is.EquivalentTo(new[] { "a", "b", "c" }));
        Assert.That(Enumerable.Range(0, 1000).Count(_ => draws.OneIn(4)), Is.InRange(150, 350));
    }
}
