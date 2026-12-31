using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>MG5 R24: the opening accrued interest of many accounts.</summary>
public sealed class OpeningInterestReadingTests : InterestFixture
{
    private static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate AsAt = BusinessDate.Of(2026, 12, 5);

    private OpeningInterestReading Opening => new(Transactions());

    [Test]
    public async Task Each_account_that_has_one_is_given_with_the_money_that_it_rounds_to()
    {
        await Start(TheDate);
        await Database.TakeOnCustomer("C000005", clock: Clock);
        var (whole, up, down, zero) = (await Brought(1, 13.16m), await Brought(2, 0.005m), await Brought(3, 0.004m), await Brought(4, 0m));
        var paysNone = await Brought(5, 0m, await ProductThatPaysNone());
        var ofTheCore = await IdOf(await Database.OpenAccount(Snzd, clock: Clock));

        var read = await Opening.Read([whole, up, down, zero, paysNone, ofTheCore], CancellationToken.None);

        Assert.That(read, Is.EquivalentTo(new Dictionary<AccountId, OpeningInterestOfAnAccount>
        {
            [whole] = new(Unrounded(13.16m), NzdOf(13.16m), AsAt),
            [up] = new(Unrounded(0.005m), NzdOf(0.01m), AsAt),
            [down] = new(Unrounded(0.004m), NzdOf(0m), AsAt),
            [zero] = new(Unrounded(0m), NzdOf(0m), AsAt),
        }));
    }

    [Test]
    public async Task In_a_picture_an_account_that_was_taken_on_since_has_none()
    {
        await Start(TheDate);
        await Database.TakeOnCustomer("C000005", clock: Clock);
        var before = await Brought(1, 1m);

        var read = await Transactions().Picture(
            async (picture, token) =>
            {
                await Opening.Read(picture, [before], token);
                var after = await Brought(2, 2m);
                return await Opening.Read(picture, [before, after], token);
            },
            CancellationToken.None);

        Assert.That(read.Keys, Is.EqualTo(new[] { before }));
    }

    [TestCase(0)]
    [TestCase(1_001)]
    public async Task A_list_of_none_and_one_of_too_many_are_mistakes_of_the_caller(int count)
    {
        await Start(TheDate);

        Assert.That(() => Opening.Read([.. Enumerable.Range(1, count).Select(id => AccountId.Of(id))], CancellationToken.None), Throws.ArgumentException);
    }

    /// <summary>Takes an account on that brings this interest, under SNZD unless another product is given, and gives its account id.</summary>
    private async Task<AccountId> Brought(int place, decimal interest, ProductCode? product = null) => await IdOf(await Database.TakeOnAccount(
        new AccountToTakeOn
        {
            Number = TakingOnFixtures.NumberKeptElsewhere(100 + place),
            Customer = CustomerNumber.Of("C000005"),
            Product = product ?? Snzd,
            FirstOpenedOn = BusinessDate.Of(2025, 3, 22),
            UnusedSince = BusinessDate.Of(2026, 11, 20),
            Balance = NzdOf(1000m),
        },
        interest,
        Clock));
}
