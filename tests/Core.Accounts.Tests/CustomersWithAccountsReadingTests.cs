using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE7 R1: the customers with their accounts, one of them and in pages.</summary>
public sealed class CustomersWithAccountsReadingTests : RestraintFixture
{
    /// <summary>A customer number below every one that the core issues.</summary>
    private static readonly CustomerNumber BeforeTheFirst = CustomerNumber.Of("C000000");

    [Test]
    public async Task A_customer_is_given_with_its_kind_its_name_and_every_account_in_the_order_of_their_ids()
    {
        await InFastForward();
        var (customer, savings, plain, cash) = (await Customer(Kauri), await Savings(), await Product(), await Cash());
        var holds = await Account(new AccountContent(customer, savings));
        await AccountOfAnother();
        var (dormant, closed) = (await Account(new AccountContent(customer, plain)), await Account(new AccountContent(customer, savings)));
        await Posted(Credit(holds, NzdOf(140m), cash));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));

        var read = await Read(customer);

        Assert.That((read?.Number, read?.Kind, read?.Name), Is.EqualTo((customer, Kauri.Kind, Kauri.Name)));
        Assert.That(read!.Accounts, Is.EqualTo(new[]
        {
            new AccountWithProduct(await IdOf(holds), holds, customer, Kauri.Kind, savings, Nzd, First, AccountState.Open, NzdOf(140m), First),
            new AccountWithProduct(await IdOf(dormant), dormant, customer, Kauri.Kind, plain, Nzd, First, AccountState.Dormant, NzdOf(0m), First),
            new AccountWithProduct(await IdOf(closed), closed, customer, Kauri.Kind, savings, Nzd, First, AccountState.Closed, NzdOf(0m), First),
        }));
    }

    [Test]
    public async Task A_customer_with_no_account_has_an_empty_list_and_a_number_that_nobody_has_gives_none()
    {
        await InFastForward();
        var customer = await Customer(Aroha);

        var read = await Read(customer);

        Assert.That((read?.Number, read?.Kind, read?.Name, read?.Accounts.Count), Is.EqualTo((customer, Aroha.Kind, Aroha.Name, 0)));
        Assert.That(await Read(CustomerNumber.Of("C000004")), Is.Null);
    }

    [Test]
    public async Task The_customers_after_a_number_are_given_in_pages_in_the_order_of_their_numbers()
    {
        await InFastForward();
        var product = await Product();
        var customers = new List<CustomerNumber>();
        foreach (var content in new[] { Aroha, Kauri, Aroha, Kauri, Aroha })
        {
            customers.Add(await Customer(content));
        }

        // The accounts are opened in another order than the customers, and the third customer has none.
        var accounts = new Dictionary<CustomerNumber, List<AccountNumber>>();
        foreach (var at in new[] { 4, 0, 1, 3, 0 })
        {
            var account = await Account(new AccountContent(customers[at], product));
            accounts.TryAdd(customers[at], []);
            accounts[customers[at]].Add(account);
        }

        var pages = new[] { await After(BeforeTheFirst, 2), await After(customers[1], 2), await After(customers[3], 2) };

        Assert.That(pages.Select(page => page.Select(its => its.Number)), Is.EqualTo(new[] { customers[..2], customers[2..4], customers[4..] }), "the last is fewer than the size");
        Assert.That(await After(customers[4], 2), Is.Empty);
        foreach (var its in pages.SelectMany(page => page))
        {
            Assert.That((its.Kind, its.Name), Is.EqualTo(customers.IndexOf(its.Number) % 2 == 0 ? (Aroha.Kind, Aroha.Name) : (Kauri.Kind, Kauri.Name)));
            Assert.That(its.Accounts.Select(account => account.Number), Is.EqualTo(accounts.GetValueOrDefault(its.Number) ?? []), its.Number.Value);
            Assert.That(its.Accounts, Is.EqualTo((await Read(its.Number))!.Accounts), "what the read of one customer gives");
        }
    }

    [TestCase(0)]
    [TestCase(101)]
    public async Task A_size_that_is_no_size_of_a_page_is_a_mistake_of_the_caller(int size)
    {
        await OnTheSharedDatabase();

        Assert.That(() => After(BeforeTheFirst, size), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task An_account_of_CL_is_given_with_no_product()
    {
        await InFastForward();
        var customer = await Customer(Kauri);
        var old = await AnAccountOfCl(customer, await Deposits(), NewRequest());

        var (one, page) = (await Read(customer), await After(BeforeTheFirst, 100));

        Assert.That(one?.Accounts.Select(account => (account.Number, account.Product)), Is.EqualTo(new[] { (old, (Products.Domain.ProductCode?)null) }));
        Assert.That(page.Single().Accounts, Is.EqualTo(one!.Accounts));
    }

    [Test]
    public async Task In_a_picture_the_accounts_of_a_customer_are_of_the_moment_at_which_it_was_begun()
    {
        await InFastForward();
        var (customer, other, product, cash) = (await Customer(), await Customer(), await Product(), await Cash());
        var (from, to) = (await Account(new AccountContent(customer, product)), await Account(new AccountContent(customer, product)));
        await Posted(Credit(from, NzdOf(100m), cash));

        var (one, page) = await Transactions().Picture(
            async (picture, token) =>
            {
                // The first read begins the picture. It is of another customer.
                await Reading.Read(picture, other, token);
                await Posted(Transfer(from, to, NzdOf(30m)));
                return (await Reading.Read(picture, customer, token), await Reading.Read(picture, BeforeTheFirst, 100, token));
            },
            CancellationToken.None);

        Assert.That(Balances(one), Is.EqualTo(new[] { NzdOf(100m), NzdOf(0m) }));
        Assert.That(Balances(page.FirstOrDefault()), Is.EqualTo(new[] { NzdOf(100m), NzdOf(0m) }));
        Assert.That(Balances(await Read(customer)), Is.EqualTo(new[] { NzdOf(70m), NzdOf(30m) }), "a picture that was begun after the transfer");
        Assert.That(Balances((await After(BeforeTheFirst, 100)).FirstOrDefault()), Is.EqualTo(new[] { NzdOf(70m), NzdOf(30m) }));
    }

    [Test]
    public async Task Both_are_answered_while_another_transaction_holds_the_lock_on_an_account()
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        var customer = (await ReadAccount(account))!.Customer;

        await using var held = await HeldBalance.AsAPosting(Database, account);

        Assert.That(Balances(await Read(customer, Brief)), Is.EqualTo(new[] { NzdOf(100m) }));
        Assert.That(Balances((await After(BeforeTheFirst, 100, Brief)).FirstOrDefault()), Is.EqualTo(new[] { NzdOf(100m) }));
    }

    [Test]
    public async Task Both_are_answered_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var customer = await Customer(Aroha);
        await StartAlone();

        Assert.That((await Read(customer))?.Number, Is.EqualTo(customer));
        Assert.That((await After(BeforeTheFirst, 100)).Select(its => its.Number), Is.EqualTo(new[] { customer }));
    }

    private static CustomersWithAccountsReading Reading { get; } = new();

    private Task<CustomerWithAccounts?> Read(CustomerNumber customer, TimeSpan? lockTimeout = null) =>
        Transactions(lockTimeout).Picture((picture, token) => Reading.Read(picture, customer, token), CancellationToken.None);

    private Task<IReadOnlyList<CustomerWithAccounts>> After(CustomerNumber after, int size, TimeSpan? lockTimeout = null) =>
        Transactions(lockTimeout).Picture((picture, token) => Reading.Read(picture, after, size, token), CancellationToken.None);

    private static IEnumerable<Money>? Balances(CustomerWithAccounts? customer) => customer?.Accounts.Select(account => account.Kept);

    /// <summary>An account of another customer, whose id is between those of the customer that the test reads.</summary>
    private async Task AccountOfAnother() => await NewAccount();
}
