using MyBank.Migration.Domain;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R15: the pages of a load.</summary>
public sealed class PagesTests
{
    [TestCase(0, new int[0])]
    [TestCase(1, new[] { 1 })]
    [TestCase(500, new[] { 500 })]
    [TestCase(501, new[] { 500, 1 })]
    [TestCase(1000, new[] { 500, 500 })]
    public void A_page_has_so_many_records_at_most(int records, int[] pages)
    {
        var all = Enumerable.Range(1, records).ToList();

        var cut = Pages.Of(all, 500).ToList();

        Assert.That(cut.Select(page => page.Count), Is.EqualTo(pages));
        Assert.That(cut.SelectMany(page => page), Is.EqualTo(all), "each once, and in their order");
    }

    [Test]
    public void Three_hundred_accounts_with_5000_holds_are_a_page_and_the_next_that_brings_one_begins_another()
    {
        // 299 with 16 holds each and one with 216: 5,000.
        var holds = Enumerable.Repeat(16, 299).Append(216).Append(1).Append(0).ToList();

        Assert.That(Pages.Of(holds, 500, its => its, 5_000).Select(page => page.Count), Is.EqualTo(new[] { 300, 2 }));
    }

    [Test]
    public void One_with_as_many_holds_as_a_page_may_bring_shares_its_page_with_those_that_bring_none() =>
        Assert.That(Pages.Of([0, 5_000, 0, 1, 5_000], 500, its => its, 5_000).Select(page => page.Count), Is.EqualTo(new[] { 3, 1, 1 }));
}
