using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Tests.Support;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R8: reading products.</summary>
public sealed class ProductReadingTests : ProductsFixture
{
    [Test]
    public async Task A_product_that_pays_interest_is_read_with_its_rate_sets()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var code = await Product(Savings(deposits));

        var read = await Read(code);

        Assert.That(read.Product, Is.EqualTo(new Product(code, ProductName.Of("Savings account"), Nzd, deposits, true, Actual365, Today, "local", Afternoon)));
        Assert.That(read.RateSets, Is.EqualTo(new[] { new RateSet(RateSetNumber.First, Today, new RateSetSpan.NothingEndsIt(), OneTier, Today, "local", Afternoon) }));
    }

    [Test]
    public async Task A_product_that_pays_none_is_read_with_no_day_count_and_no_rate_set()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var code = await Product(Plain(deposits));

        var read = await Read(code);

        Assert.That(read.Product, Is.EqualTo(new Product(code, ProductName.Of("Corporate account"), Nzd, deposits, false, null, Today, "local", Afternoon)));
        Assert.That(read.RateSets, Is.Empty);
    }

    [Test]
    public async Task The_tiers_are_read_in_the_order_of_their_places()
    {
        await OnTheSharedDatabase();

        var read = await Read(await Product(Savings(await Deposits(), ThreeTiers)));

        Assert.That(read.RateSets.Single().Tiers, Is.EqualTo(ThreeTiers));
    }

    [Test]
    public async Task A_code_that_no_product_has_is_unknown()
    {
        await OnTheSharedDatabase();

        Assert.That(await Products.Read(NewCode(), CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task Every_product_is_read_in_the_order_of_the_codes_with_what_its_opening_wrote()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var mine = new[] { await Product(Savings(deposits)), await Product(Plain(deposits)), await Product(Savings(deposits, ThreeTiers)) };

        var read = await Products.Read(CancellationToken.None);

        Assert.That(read.Select(product => product.Code.Value), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        var expected = new List<Product>();
        foreach (var code in mine.OrderBy(code => code.Value, StringComparer.Ordinal))
        {
            expected.Add((await Read(code)).Product);
        }

        Assert.That(read.Where(product => mine.Contains(product.Code)), Is.EqualTo(expected));
    }

    [Test]
    public async Task The_codes_are_in_the_order_of_the_binary_collation()
    {
        await InFastForward();
        var deposits = await Deposits();
        foreach (var code in new[] { "B", "A1", "A-1", "AB", "1" })
        {
            await OpenProduct(ProductCode.Of(code), Plain(deposits));
        }

        Assert.That((await Products.Read(CancellationToken.None)).Select(product => product.Code.Value), Is.EqualTo(new[] { "1", "A-1", "A1", "AB", "B" }));
    }

    [Test]
    public async Task A_core_with_no_product_has_an_empty_list()
    {
        await InFastForward();

        Assert.That(await Products.Read(CancellationToken.None), Is.Empty);
    }

    [Test]
    public async Task Both_reads_are_answered_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var (one, all) = (await Read(code), await Products.Read(CancellationToken.None));
        await StartAlone();

        Assert.That((await Read(code)).Product, Is.EqualTo(one.Product));
        Assert.That((await Read(code)).RateSets, Is.EqualTo(one.RateSets));
        Assert.That(await Products.Read(CancellationToken.None), Is.EqualTo(all));
        Assert.That(all, Has.Count.EqualTo(1));
    }
}
