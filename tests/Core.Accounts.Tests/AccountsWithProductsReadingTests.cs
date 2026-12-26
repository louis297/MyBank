using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE1 R18, PE2 R10, PE6 R7 and PE4 R5: the accounts with their customers, their products, their states and their kept balances, in pages and of a list.</summary>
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

    /// <summary>PE5 R14.</summary>
    [Test]
    public async Task Each_account_has_the_date_since_which_it_is_unused_in_a_page_and_in_a_list()
    {
        await InFastForward();
        var (used, unused) = (await AccountWith(NzdOf(100m)), await NewAccount());
        await OnDay(3);
        await Posted(Debit(used, NzdOf(10m), await Cash()));

        var (page, list) = (await Read(null, 1_000), await These(await IdOf(unused), await IdOf(used)));

        Assert.That(page.Select(account => (account.Number, account.UnusedSince)), Is.EqualTo(new[] { (used, Day(3)), (unused, First) }));
        Assert.That(list, Is.EqualTo(page));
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

    [Test]
    public async Task The_accounts_of_a_list_are_given_in_the_order_of_their_ids()
    {
        await InFastForward();
        var six = await FiveAccountsAndOneOfCl();
        var dormant = await AccountWith(NzdOf(100m));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        var id = await IdOf(dormant);

        var read = await These(id, AccountId.Of(long.MaxValue), six[5].Id, six[1].Id);

        Assert.That(read.Take(2), Is.EqualTo(new[] { six[1], six[5] }));
        Assert.That(read.Skip(2).Select(account => (account.Id, account.State, account.Kept)), Is.EqualTo(new[] { (id, AccountState.Dormant, NzdOf(100m)) }));
        Assert.That(await These(AccountId.Of(long.MaxValue)), Is.Empty, "nobody has the id");
    }

    [Test]
    public async Task A_list_is_of_1_to_1000_accounts()
    {
        await OnTheSharedDatabase();

        Assert.That(() => These(), Throws.ArgumentException);
        Assert.That(() => These([.. Enumerable.Range(1, 1_001).Select(id => AccountId.Of(id))]), Throws.ArgumentException);
        Assert.That(await These([.. Enumerable.Range(1, 1_000).Select(id => AccountId.Of(long.MaxValue - id))]), Is.Empty);
    }

    [Test]
    public async Task The_accounts_of_a_list_are_read_in_the_transaction_of_the_caller()
    {
        await InFastForward();
        var id = await IdOf(await AccountWith(NzdOf(100m)));

        IReadOnlyList<AccountWithProduct> inside = [], outside = [];

        await Transactions().Run(
            async (transaction, token) =>
            {
                await using var context = transaction.AccountsContext();
                var row = await context.AccountBalances.SingleAsync(its => its.AccountId == id.Value, token);
                row.Hold(Holds(NzdOf(150m), 1));
                await context.SaveChangesAsync(token);
                inside = await Reading.Read(transaction, [id], token);
                outside = await These(id);
                row.Hold(Holds(NzdOf(100m), 1));
                await context.SaveChangesAsync(token);
                return true;
            },
            CancellationToken.None);

        Assert.That((inside.Single().Kept, outside.Single().Kept), Is.EqualTo((NzdOf(150m), NzdOf(100m))), "it sees what the transaction wrote");
    }

    /// <summary>Five accounts of a person and of an organisation under two products, and an account of CL as the sixth, each as the read is to give it.</summary>
    private async Task<IReadOnlyList<AccountWithProduct>> FiveAccountsAndOneOfCl()
    {
        var (person, organisation, savings, plain) = (await Customer(Aroha), await Customer(Kauri), await Savings(), await Product());
        var accounts = new List<AccountWithProduct>();
        foreach (var (customer, kind, product) in new[]
        {
            (person, CustomerKind.Person, savings), (organisation, CustomerKind.Organisation, plain), (person, CustomerKind.Person, plain),
            (organisation, CustomerKind.Organisation, savings), (person, CustomerKind.Person, plain),
        })
        {
            var number = await Account(new AccountContent(customer, product));
            accounts.Add(new AccountWithProduct(await IdOf(number), number, customer, kind, product, Nzd, First, AccountState.Open, NzdOf(0m), First));
        }

        var old = await AnAccountOfCl(organisation, await Deposits(), NewRequest());
        accounts.Add(new AccountWithProduct(await IdOf(old), old, organisation, CustomerKind.Organisation, null, Nzd, First, AccountState.Open, NzdOf(0m), First));
        return accounts;
    }

    private AccountsWithProductsReading Reading => new(AccountsStore.Contexts(Database.Core));

    private Task<IReadOnlyList<AccountWithProduct>> Read(AccountId? after, int size) => Reading.Read(after, size, CancellationToken.None);

    private Task<IReadOnlyList<AccountWithProduct>> These(params AccountId[] accounts) => Reading.Read(accounts, CancellationToken.None);
}
