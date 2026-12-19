namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG3 R3, R4: a draw.</summary>
public sealed class DrawTests
{
    [TestCase(1, "test", 17997304406493222647UL)]
    [TestCase(1, "", 1165670751537207829UL)]
    [TestCase(2, "test", 17346086251309987045UL)]
    public void The_values_under_the_rules(int seed, string name, ulong value)
    {
        Assert.That(new Draw(seed, name).Value, Is.EqualTo(value));
    }

    [Test]
    public void The_first_value_gives_7_from_0_to_9_6_from_1_to_6_260104_from_100_to_500000_and_not_one_chance_in_5()
    {
        var draw = new Draw(1, "test");

        Assert.That(draw.Between(0, 9), Is.EqualTo(7));
        Assert.That(draw.Between(1, 6), Is.EqualTo(6));
        Assert.That(draw.Between(100, 500000), Is.EqualTo(260104));
        Assert.That(draw.OneIn(5), Is.False);
    }

    [Test]
    public void The_same_seed_and_name_give_the_same_value_and_another_name_or_seed_another()
    {
        var value = new Draw(7, "customers/2026-11-02").Value;

        Assert.That(new Draw(7, "customers/2026-11-02").Value, Is.EqualTo(value));
        Assert.That(new Draw(7, "customers/2026-11-03").Value, Is.Not.EqualTo(value));
        Assert.That(new Draw(8, "customers/2026-11-02").Value, Is.Not.EqualTo(value));
    }

    [Test]
    public void A_draw_from_3_to_3_is_3_and_one_from_5_to_4_is_refused()
    {
        Assert.That(new Draw(1, "test").Between(3, 3), Is.EqualTo(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Draw(1, "test").Between(5, 4));
    }

    [Test]
    public void Ten_thousand_draws_from_0_to_9_give_each_of_the_ten_at_least_800_times()
    {
        var counts = new int[10];
        for (var index = 0; index < 10_000; index++)
        {
            counts[new Draw(1, $"spread/{index}").Between(0, 9)]++;
        }

        Assert.That(counts, Has.All.GreaterThanOrEqualTo(800));
    }
}
