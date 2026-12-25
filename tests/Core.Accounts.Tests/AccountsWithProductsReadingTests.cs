using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE1 R18: the accounts with their products, in pages.</summary>
public sealed class AccountsWithProductsReadingTests : AccountPostingFixture
{
    [Test]
    public async Task Every_account_is_given_once_in_pages_in_the_order_of_the_account_ids()
    {
        await InFastForward();
        var six = await FiveAccountsAndOneOfCl();

        var first = await Read(null, 4);
        var second = await Read(first[^1].Id, 4);

        Assert.That(first, Is.EqualTo(six.Take(4)));
        Assert.That(second, Is.EqualTo(six.Skip(4)), "fewer than the size: there are no more");
        Assert.That(second[^1].Product, Is.Null, "the account of CL");
        Assert.That(await Read(second[^1].Id, 4), Is.Empty);
        Assert.That(await Read(null, 1_000), Is.EqualTo(six));
        Assert.That(await Read(null, 1), Is.EqualTo(six.Take(1)));
    }

    [Test]
    public async Task A_core_with_no_account_gives_none()
    {
        await InFastForward();

        Assert.That(await Read(null, 4), Is.Empty);
    }

    [TestCase(0)]
    [TestCase(1_001)]
    public async Task A_size_that_is_no_size_of_a_page_is_a_mistake_of_the_caller(int size)
    {
        await OnTheSharedDatabase();

        Assert.That(() => Read(null, size), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task The_read_answers_as_before_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var six = await FiveAccountsAndOneOfCl();
        await StartAlone();

        Assert.That(await Read(null, 1_000), Is.EqualTo(six));
    }

    /// <summary>Five accounts under two products, and an account of CL as the sixth, each as the read is to give it.</summary>
    private async Task<IReadOnlyList<AccountWithProduct>> FiveAccountsAndOneOfCl()
    {
        var (customer, savings, plain) = (await Customer(), await Savings(), await Product());
        var accounts = new List<AccountWithProduct>();
        foreach (var product in new[] { savings, plain, plain, savings, plain })
        {
            var number = await Account(new AccountContent(customer, product));
            accounts.Add(new AccountWithProduct(await IdOf(number), number, product, Nzd, First));
        }

        var old = await AnAccountOfCl(customer, await Deposits(), NewRequest());
        accounts.Add(new AccountWithProduct(await IdOf(old), old, null, Nzd, First));
        return accounts;
    }

    private Task<IReadOnlyList<AccountWithProduct>> Read(AccountId? after, int size) =>
        new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)).Read(after, size, CancellationToken.None);
}
