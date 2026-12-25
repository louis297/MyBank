using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE1 R18 and PE2 R10: the accounts with their products, their states and their kept balances, in pages.</summary>
public sealed class AccountsWithProductsReadingTests : RestraintFixture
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

    [Test]
    public async Task Each_account_is_given_with_its_state_and_its_kept_balance()
    {
        await InFastForward();
        var (holds, dormant) = (await AccountWithHold(140m, 40m), await NewAccount());
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        var (closed, _) = await ClosedAccount(await Cash());

        var read = await Read(null, 1_000);

        Assert.That(read.Select(account => (account.Number, account.State, account.Kept)), Is.EqualTo(new[]
        {
            (holds, AccountState.Open, NzdOf(140m)), (dormant, AccountState.Dormant, NzdOf(0m)), (closed, AccountState.Closed, NzdOf(0m)),
        }));
    }

    [Test]
    public async Task In_the_transaction_of_the_caller_it_sees_what_that_wrote_and_on_its_own_it_does_not()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        var id = await IdOf(account);
        IReadOnlyList<AccountWithProduct> inside = [], outside = [];
        Account? one = null;

        await Transactions().Run(
            async (transaction, token) =>
            {
                await using var context = transaction.AccountsContext();
                var row = await context.AccountBalances.SingleAsync(its => its.AccountId == id.Value, token);
                row.Hold(Holds(NzdOf(140m), 1));
                await context.SaveChangesAsync(token);
                inside = await Reading.Read(transaction, null, 1_000, token);
                one = await new AccountReading(AccountsStore.Contexts(Database.Core)).Read(transaction, account, token);
                outside = await Read(null, 1_000);
                row.Hold(Holds(NzdOf(100m), 1));
                await context.SaveChangesAsync(token);
                return true;
            },
            CancellationToken.None);

        Assert.That(inside.Single().Kept, Is.EqualTo(NzdOf(140m)));
        Assert.That(one!.Balance.Kept, Is.EqualTo(NzdOf(140m)), "the read of one account, in the transaction");
        Assert.That(outside.Single().Kept, Is.EqualTo(NzdOf(100m)));
        Assert.That(await Read(null, 1_000), Is.EqualTo(outside));
    }

    /// <summary>Five accounts under two products, and an account of CL as the sixth, each as the read is to give it.</summary>
    private async Task<IReadOnlyList<AccountWithProduct>> FiveAccountsAndOneOfCl()
    {
        var (customer, savings, plain) = (await Customer(), await Savings(), await Product());
        var accounts = new List<AccountWithProduct>();
        foreach (var product in new[] { savings, plain, plain, savings, plain })
        {
            var number = await Account(new AccountContent(customer, product));
            accounts.Add(new AccountWithProduct(await IdOf(number), number, product, Nzd, First, AccountState.Open, NzdOf(0m)));
        }

        var old = await AnAccountOfCl(customer, await Deposits(), NewRequest());
        accounts.Add(new AccountWithProduct(await IdOf(old), old, null, Nzd, First, AccountState.Open, NzdOf(0m)));
        return accounts;
    }

    private AccountsWithProductsReading Reading => new(AccountsStore.Contexts(Database.Core));

    private Task<IReadOnlyList<AccountWithProduct>> Read(AccountId? after, int size) => Reading.Read(after, size, CancellationToken.None);
}
