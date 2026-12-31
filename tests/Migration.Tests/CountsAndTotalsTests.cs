using System.Text.Json.Nodes;
using MyBank.Migration.Domain;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R26 to R29: the layers <c>counts</c> and <c>totals</c>, as domain code.</summary>
public sealed class CountsAndTotalsTests : LayerFixture
{
    [Test]
    public async Task Each_count_of_the_small_package_agrees_with_what_the_rules_state()
    {
        var package = await Read();

        var layer = CountsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer), Is.EqualTo(new[]
        {
            "customers | 8 | CR8 -2 | 6 | agrees",
            "tax-numbers | 7 | CR8 -1, CR10 -1 | 5 | agrees",
            "accounts | 15 | CR1 -2, CR2 -1, CR3 -1, CR4 -1 | 10 | agrees",
            "accounts-by-currency NZD | 9 | CR1 -1, CR2 -1, CR3 -1, CR4 -1 | 5 | agrees",
            "accounts-by-currency USD | 6 | CR1 -1, CR2 0, CR3 0, CR4 0 | 5 | agrees",
            "accounts-in-use SNZD NZD | 5 | CR5 -5 | 0 | agrees",
            "accounts-in-use SNZD-OLD NZD | 0 | CR5 5 | 5 | agrees",
            "accounts-in-use SUSD USD | 5 | CR5 0 | 5 | agrees",
            "blocks allActivity | 1 | CR6 1 | 2 | agrees",
            "blocks credits | 1 | CR6 -1 | 0 | agrees",
            "blocks debits | 1 | - | 1 | agrees",
            "accounts-on-hold NZD | 2 | - | 2 | agrees",
            "accounts-on-hold USD | 1 | - | 1 | agrees",
        }));
        Assert.That(layer.Numbers.Select(numbers => (numbers.Of, numbers.ControlTotal, numbers.Agrees)), Is.EqualTo(new[]
        {
            ("customers", package.Totals.Customers.Sha256, true), ("accounts", package.Totals.Accounts.Sha256, true),
        }));
        Assert.That((layer.Name, layer.FirstSide, layer.Passes, layer.Differing), Is.EqualTo(("counts", "control-totals", true, 0)));
    }

    [Test]
    public async Task Each_total_of_the_small_package_agrees_with_what_the_rules_state()
    {
        var package = await Read();

        var layer = TotalsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer), Is.EqualTo(new[]
        {
            "balances NZD | 122095.49 | CR3 -0.87, CR7 -0.01 | 122094.61 | agrees",
            "balances USD | 30585.245 | CR3 0, CR7 0.005 | 30585.25 | agrees",
            "on-hold NZD | 134.5 | - | 134.5 | agrees",
            "on-hold USD | 1.25 | - | 1.25 | agrees",
        }));
        Assert.That((layer.Name, layer.FirstSide, layer.Passes, layer.Differing), Is.EqualTo(("totals", "control-totals", true, 0)));
    }

    [Test]
    public async Task An_account_that_two_rules_name_is_counted_once_under_the_first()
    {
        var written = SmallPackage.Write();
        written.Named[3].Add("99-0001-0000061-006 C000007 NZD 0");
        var package = await Read(written);

        var layer = CountsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer, "accounts"), Is.EqualTo("accounts | 15 | CR1 -2, CR2 -1, CR3 -1, CR4 -1 | 10 | agrees"));
        Assert.That(layer.Passes, Is.True);
    }

    [Test]
    public async Task One_customer_and_one_account_fewer_differ_by_their_counts_and_by_their_numbers()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);

        var layer = CountsLayer.Of(package, whole with { Customers = [.. whole.Customers.Skip(1)], Accounts = [.. whole.Accounts.Skip(1)] });

        Assert.That(layer.Numbers.Select(numbers => (numbers.Of, numbers.Agrees)), Is.EqualTo(new[] { ("customers", false), ("accounts", false) }));
        Assert.That(TextOf(layer, "customers"), Is.EqualTo("customers | 8 | CR8 -2 | 5 | differs -1"));
        Assert.That(layer.Passes, Is.False);
        Assert.That(layer.Differing, Is.EqualTo(2 + layer.Figures.Count(figure => !figure.Agrees)));
    }

    /// <summary>R28: as many came as left, and they are not the same ones.</summary>
    [Test]
    public async Task Another_customer_in_the_place_of_one_differs_by_the_numbers_alone()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var another = whole.Customers[0] with { Number = MyBank.Core.Accounts.Domain.CustomerNumber.Of("C000009") };

        var layer = CountsLayer.Of(package, whole with { Customers = [another, .. whole.Customers.Skip(1)] });

        Assert.That(layer.Numbers.Select(numbers => numbers.Agrees), Is.EqualTo(new[] { false, true }));
        Assert.That(layer.Figures.All(figure => figure.Agrees), Is.True);
        Assert.That((layer.Passes, layer.Differing), Is.EqualTo((false, 1)));
    }

    [Test]
    public async Task Without_a_block_the_three_figures_of_the_blocks_are_there()
    {
        var written = SmallPackage.Write();
        written.Named[6].Clear();
        foreach (var account in written.Records["accounts.jsonl"])
        {
            account["freeze"] = null;
        }

        var package = await Read(written);

        var layer = CountsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer).Where(figure => figure.StartsWith("blocks", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            "blocks allActivity | 0 | CR6 0 | 0 | agrees", "blocks credits | 0 | CR6 0 | 0 | agrees", "blocks debits | 0 | - | 0 | agrees",
        }));
    }

    [Test]
    public async Task An_account_under_a_product_that_nothing_names_is_a_figure_of_its_own()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var moved = whole.Accounts[0] with { Product = MyBank.Core.Products.Domain.ProductCode.Of("OTHER") };

        var layer = CountsLayer.Of(package, whole with { Accounts = [moved, .. whole.Accounts.Skip(1)] });

        Assert.That(TextOf(layer).Where(figure => figure.StartsWith("accounts-in-use", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            "accounts-in-use OTHER NZD | 0 | CR5 0 | 1 | differs 1",
            "accounts-in-use SNZD NZD | 5 | CR5 -5 | 0 | agrees",
            "accounts-in-use SNZD-OLD NZD | 0 | CR5 5 | 4 | differs -1",
            "accounts-in-use SUSD USD | 5 | CR5 0 | 5 | agrees",
        }));
    }

    /// <summary>R27. The control total says a thousandth less than the legacy bank's figure was, which nothing states.</summary>
    [Test]
    public async Task A_thousandth_more_differs_by_a_thousandth()
    {
        var written = SmallPackage.Write();
        written.Totals = totals => totals["balances"]![0]!["amount"] = JsonValue.Create("122095.489");
        var package = await Read(written);

        var layer = TotalsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer, "balances NZD"), Is.EqualTo("balances NZD | 122095.489 | CR3 -0.87, CR7 -0.01 | 122094.61 | differs 0.001"));
        Assert.That((layer.Passes, layer.Differing), Is.EqualTo((false, 1)));
    }

    [Test]
    public async Task An_amount_on_hold_that_is_another_differs()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var released = whole.Accounts[0] with { OnHold = Money.Of(25m, whole.Accounts[0].Currency) };

        var layer = TotalsLayer.Of(package, whole with { Accounts = [released, .. whole.Accounts.Skip(1)] });

        Assert.That(TextOf(layer, "on-hold NZD"), Is.EqualTo("on-hold NZD | 134.5 | - | 124 | differs -10.5"));
    }
}
