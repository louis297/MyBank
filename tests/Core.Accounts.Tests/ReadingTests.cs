using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R8 and R13, and CL7 R18: reading a customer, and reading an account with its balance.</summary>
public sealed class ReadingTests : AccountsFixture
{
    [Test]
    public async Task A_customer_is_read_with_its_accounts_in_the_order_in_which_they_were_opened()
    {
        await OnTheSharedDatabase();
        var (number, another) = (await Customer(Kauri), await Customer());

        var before = await Read(number);

        Assert.That((before?.Number, before?.Content, before?.OpenedOn, before?.OpenedBy, before?.OpenedAt), Is.EqualTo((number, Kauri, Today, "local", Afternoon)));
        Assert.That(before?.Accounts, Is.Empty);

        var (deposits, inUsd) = (await Deposits(), await Deposits(Usd));
        var first = await Account(new AccountContent(number, Usd, inUsd));
        await Account(new AccountContent(another, Nzd, deposits));
        var second = await Account(new AccountContent(number, Nzd, deposits));
        var third = await Account(new AccountContent(number, Nzd, deposits));

        Assert.That((await Read(number))?.Accounts, Is.EqualTo(new[]
        {
            new AccountOfCustomer(first, Usd, Today), new AccountOfCustomer(second, Nzd, Today), new AccountOfCustomer(third, Nzd, Today),
        }));
    }

    [Test]
    public async Task An_account_is_read_by_its_number_with_what_its_opening_wrote()
    {
        await OnTheSharedDatabase();
        var (request, content) = (NewRequest(), new AccountContent(await Customer(), Usd, await Deposits(Usd)));
        await OpenAccount(request, content);
        var row = (await AccountRows(request)).Single();

        var account = await Read(AccountNumber.Of(row.AccountNumber));

        Assert.That(account?.Id.Value, Is.EqualTo(row.AccountId));
        Assert.That(
            (account?.Number.Value, account?.Content, account?.OpenedOn, account?.OpenedBy, account?.OpenedAt),
            Is.EqualTo((row.AccountNumber, content, Today, "local", Afternoon)));
        var balance = account!.Balance;
        Assert.That((balance?.Kept, balance?.Available, balance?.LastLineNumber), Is.EqualTo((Money.Zero(Usd), Money.Zero(Usd), 0)));
        Assert.That((balance?.State, balance?.OnHold, balance?.Freeze, account.Freeze), Is.EqualTo(((AccountState?)AccountState.Open, Money.Zero(Usd), (AccountFreezeInPlace?)null, (AccountFreeze?)null)));
    }

    [Test]
    public async Task Neither_read_tells_the_request_id()
    {
        await OnTheSharedDatabase();
        var number = await Customer();

        Assert.That(await Read(number), Is.Not.Null);
        Assert.That(
            typeof(Customer).GetProperties().Select(property => property.Name),
            Is.EquivalentTo(new[] { "Number", "Content", "OpenedOn", "OpenedBy", "OpenedAt", "Accounts" }));
        Assert.That(
            typeof(Account).GetProperties().Select(property => property.Name),
            Is.EquivalentTo(new[] { "Id", "Number", "Content", "OpenedOn", "OpenedBy", "OpenedAt", "Balance", "Freeze" }));
    }

    [Test]
    public async Task A_number_that_no_customer_or_no_account_has_reads_none()
    {
        await OnTheSharedDatabase();
        var number = await Account(new AccountContent(await Customer(), Nzd, await Deposits()));
        var withAnotherSuffix = Rule.Read($"{number.Value[..^3]}001");

        Assert.That(withAnotherSuffix, Is.Not.Null, "the rule reads it");
        Assert.That(await Read(withAnotherSuffix!), Is.Null);
        Assert.That(await Read(CustomerNumber.Of("C000004")), Is.Null, "the core issues no such number");
    }

    [Test]
    public async Task Both_reads_answer_as_before_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var customer = await Customer();
        var account = await Account(new AccountContent(customer, Nzd, await Deposits()));
        var before = await Read(account);
        await StartAlone();

        Assert.That((await Read(customer))?.Accounts, Is.EqualTo(new[] { new AccountOfCustomer(account, Nzd, First) }));
        Assert.That(await Read(account), Is.EqualTo(before));
        Assert.That(before, Is.Not.Null);
    }

    [Test]
    public async Task An_account_of_another_rule_is_read_by_its_number()
    {
        await InFastForward();
        Rule = new AnotherRule();
        var content = new AccountContent(await Customer(), Nzd, await Deposits());

        foreach (var text in new[] { "T00000001", "T00000003" })
        {
            var number = await Account(content);

            Assert.That(number.Value, Is.EqualTo(text));
            Assert.That((await Read(Rule.Read(text)!))?.Number, Is.EqualTo(number));
        }
    }

    private Task<Customer?> Read(CustomerNumber number) => new CustomerReading(AccountsStore.Contexts(Database.Core)).Read(number, CancellationToken.None);

    private Task<Account?> Read(AccountNumber number) => new AccountReading(AccountsStore.Contexts(Database.Core)).Read(number, CancellationToken.None);
}
