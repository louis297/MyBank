using Microsoft.Data.SqlClient;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Protection;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Interest.Tests.Support.Viewed;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE7 R6, R7 and R9, and MG3 R22: the single customer views, as they are read. The customers of a test are those of the fixture, who are exempt from tax.</summary>
public sealed class SingleCustomerViewReadingTests : InterestFixture
{
    private static readonly Currency Usd = Currency.FromCode("USD");

    /// <summary>A customer number below every one that the core issues.</summary>
    private static readonly CustomerNumber BeforeTheFirst = CustomerNumber.Of("C000000");

    [Test]
    public async Task The_second_customer_of_the_table_after_nine_closes()
    {
        await Start(more: Usd);
        var aroha = await Customer("Aroha Ngata");
        var susd = await Susd();
        var (dollars, others) = (await AccountOf(aroha, 1825m), await DollarsOf(aroha, 1000m, susd));
        await CloseUpTo(Day(10));

        var read = await Views().Read(aroha, CancellationToken.None);

        Assert.That((read?.Rule, read?.Limit), Is.EqualTo(("nzDcs", NzdOf(100_000m))));
        var view = read!.View;
        Assert.That((view.Customer, view.CustomerKind, view.CustomerName.Value), Is.EqualTo((aroha, CustomerKind.Person, "Aroha Ngata")));
        Assert.That(view.Accounts, Is.EqualTo(new[]
        {
            new AccountOfAView(
                new AccountToView(dollars, Snzd, AccountState.Open, NzdOf(1825m), Unrounded(1.6425m), Day(9)),
                new DepositOfAnAccount.Protected(NzdOf(1825m), NzdOf(1.64m))),
            new AccountOfAView(
                new AccountToView(others, susd, AccountState.Open, Money.Of(1000m, Usd), UnroundedAmount.FromCalculation(0.45m, Usd), Day(9)),
                new DepositOfAnAccount.NotProtected("foreignCurrency")),
        }));
        Assert.That(Sums(view), Is.EqualTo("1: 1826.64 NZD = 1826.64 NZD + 0.00 NZD"));

        // By another rule, with nothing else changed.
        var byFlat = await Views(new FlatProtectionRule()).Read(aroha, CancellationToken.None);
        Assert.That((byFlat?.Rule, byFlat?.Limit), Is.EqualTo(("flat", Money.Of(500m, Usd))));
        Assert.That(Sums(byFlat!.View), Is.EqualTo("1: 1000.00 USD = 500.00 USD + 500.00 USD"));
        Assert.That(byFlat.View.Accounts.Select(its => its.Account), Is.EqualTo(view.Accounts.Select(its => its.Account)));
        Assert.That(byFlat.View.Accounts[0].Deposit, Is.EqualTo(new DepositOfAnAccount.NotProtected("notUsd")));
    }

    /// <summary>MG3 R22: what an account was taken on with is in its accrued interest before any close, as at the day before its opening date.</summary>
    [Test]
    public async Task An_account_that_was_taken_on_counts_with_the_interest_that_it_brought()
    {
        await Start(Day(2));
        var customer = await Customer("Aroha Ngata");
        var account = await AccountTakenOn(1000m, 13.16m, customer: customer);

        var view = (await Views().Read(customer, CancellationToken.None))!.View;

        Assert.That(view.Accounts, Is.EqualTo(new[]
        {
            new AccountOfAView(
                new AccountToView(account, Snzd, AccountState.Open, NzdOf(1000m), Unrounded(13.16m), Day(1)), new DepositOfAnAccount.Protected(NzdOf(1000m), NzdOf(13.16m))),
        }));
    }

    [Test]
    public async Task The_other_customers_of_the_table_and_the_page_that_has_them_and_nothing_is_written()
    {
        await Start();
        var cnzd = await Product(Rate(1.825m));
        var (first, third, fourth, fifth) = (await Customer("Mere Walker"), await Customer("Kauri Timber Limited", CustomerKind.Organisation), await Customer("Tama Pohatu"), await Customer("Hemi Walker"));
        await AccountOf(first, 60_000m);
        await AccountOf(first, 45_000m);
        await AccountOf(third, 250_000m, cnzd);
        await AccountOf(fourth, 500m);
        var owes = await Database.OpenAccount(Snzd, fourth, Clock);
        var credit = await Credit(owes, 12m);
        await Debit(owes, 12m);
        await CloseUpTo(Day(10));
        await Reverse(credit);
        var rows = await RowsOfEveryTable();

        var page = await Views().ReadAfter(BeforeTheFirst, CancellationToken.None);

        Assert.That((page.Rule, page.Limit, page.More), Is.EqualTo(("nzDcs", NzdOf(100_000m), false)));
        Assert.That(page.Views.Select(view => (view.Customer, Sums(view))), Is.EqualTo(new[]
        {
            (first, "2: 105094.50 NZD = 100000.00 NZD + 5094.50 NZD"), (third, "1: 250112.50 NZD = 100000.00 NZD + 150112.50 NZD"),
            (fourth, "2: 500.45 NZD = 500.45 NZD + 0.00 NZD"), (fifth, "0: 0.00 NZD = 0.00 NZD + 0.00 NZD"),
        }));
        Assert.That(page.Views[1].CustomerKind, Is.EqualTo(CustomerKind.Organisation));
        var ofTheFourth = page.Views[2].Accounts[1];
        Assert.That((ofTheFourth.Account.Balance, ofTheFourth.Deposit), Is.EqualTo((NzdOf(-12m), (DepositOfAnAccount)new DepositOfAnAccount.Protected(NzdOf(0m), NzdOf(0m)))));
        foreach (var view in page.Views)
        {
            var one = (await Views().Read(view.Customer, CancellationToken.None))!.View;
            Assert.That((one.CustomerName, Sums(one)), Is.EqualTo((view.CustomerName, Sums(view))), "the read of one customer gives the same");
            Assert.That(one.Accounts, Is.EqualTo(view.Accounts));
        }

        Assert.That(await RowsOfEveryTable(), Is.EqualTo(rows), "a view writes nothing");
        Assert.That(rows, Has.Count.GreaterThan(20));
    }

    [Test]
    public async Task A_customer_number_that_no_customer_has_is_an_unknown_customer_and_nobody_is_after_the_last()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");

        Assert.That(await Views().Read(CustomerNumber.Of("C000004"), CancellationToken.None), Is.Null);
        Assert.That((await Views().Read(customer, CancellationToken.None))?.View.Customer, Is.EqualTo(customer));
        var after = await Views().ReadAfter(customer, CancellationToken.None);
        Assert.That((after.Views.Count, after.More), Is.EqualTo((0, false)));
    }

    [Test]
    public async Task A_hold_an_account_freeze_and_dormancy_change_no_amount()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        var account = await AccountOf(customer, 1825m);
        await CloseUpTo(Day(10));
        const string Before = "1: 1826.64 NZD = 1826.64 NZD + 0.00 NZD";
        Assert.That(await SumsOf(customer), Is.EqualTo(Before));

        await Hold(account, 1825m);
        Assert.That(await SumsOf(customer), Is.EqualTo(Before), "all the money is on hold");
        await Freeze(account);
        Assert.That(await SumsOf(customer), Is.EqualTo(Before), "the account is frozen for all activity");
        await ChangeState(account, AccountState.Dormant);
        Assert.That(await SumsOf(customer), Is.EqualTo(Before), "the account is dormant");
        Assert.That((await ViewOf(customer)).Accounts.Single().Account.State, Is.EqualTo(AccountState.Dormant));
    }

    [Test]
    public async Task A_closed_account_is_in_no_view_and_a_customer_who_has_no_other_is_in_the_page()
    {
        await Start();
        var (one, two) = (await Customer("Aroha Ngata"), await Customer("Hemi Walker"));
        var (closed, open, last) = (await AccountOf(one, 1825m), await AccountOf(one, 500m), await AccountOf(two, 1825m));
        await CloseUpTo(Day(10));
        foreach (var account in new[] { closed, last })
        {
            Assert.That(await PayOffCycle(account), Is.InstanceOf<PayOffCycleOutcome.Paid>());
            await Debit(account, 1826.64m);
            Assert.That(await AskFor(AccountState.Closed, account), Is.EqualTo(
                new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.Changed(AccountState.Open, AccountState.Closed))));
        }

        Assert.That((await ViewOf(one)).Accounts.Select(its => its.Account.Number), Is.EqualTo(new[] { open }));
        var page = await Views().ReadAfter(BeforeTheFirst, CancellationToken.None);
        Assert.That(page.Views.Select(view => (view.Customer, view.Accounts.Count, Sums(view))), Is.EqualTo(new[]
        {
            (one, 1, "1: 500.45 NZD = 500.45 NZD + 0.00 NZD"), (two, 0, "0: 0.00 NZD = 0.00 NZD + 0.00 NZD"),
        }));
    }

    [Test]
    public async Task An_account_with_no_interest_row_has_accrued_zero_and_has_no_date()
    {
        await Start();
        var (customer, plain) = (await Customer("Aroha Ngata"), await ProductThatPaysNone());
        await AccountOf(customer, 300m, plain);
        await CloseUpTo(Day(3));
        await AccountOf(customer, 200m);

        var view = await ViewOf(customer);

        Assert.That(
            view.Accounts.Select(its => (its.Account.Accrued, its.Account.AccruedThrough, its.Deposit)),
            Is.EqualTo(new[] { 300m, 200m }.Select(
                balance => (Unrounded(0m), (BusinessDate?)null, (DepositOfAnAccount)new DepositOfAnAccount.Protected(NzdOf(balance), NzdOf(0m))))));
        Assert.That(Sums(view), Is.EqualTo("2: 500.00 NZD = 500.00 NZD + 0.00 NZD"));
    }

    [Test]
    public async Task Accrued_interest_that_a_back_dated_debit_took_below_zero_counts_as_nothing_and_the_balance_in_full()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        var account = await AccountOf(customer, 1000m);
        await CloseUpTo(Day(32));
        await Debit(account, 900m, valueDate: First);
        await CloseUpTo(Day(33));

        var its = (await ViewOf(customer)).Accounts.Single();

        Assert.That(its.Account.Accrued, Is.LessThan(Unrounded(-1m)));
        Assert.That((its.Account.Accrued.ToString(), its.Account.Balance), Is.EqualTo((await AccruedOf(account), NzdOf(103m))));
        Assert.That(its.Deposit, Is.EqualTo(new DepositOfAnAccount.Protected(NzdOf(103m), NzdOf(0m))));
    }

    [Test]
    public async Task After_an_interest_payment_what_was_paid_is_in_the_principal()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        await AccountOf(customer, 1825m);
        await CloseUpTo(Day(32));

        var view = await ViewOf(customer);

        var its = view.Accounts.Single();
        Assert.That((its.Account.Balance, its.Account.Accrued, its.Account.AccruedThrough), Is.EqualTo((NzdOf(1830.48m), Unrounded(0.183048m), Day(31))));
        Assert.That(its.Deposit, Is.EqualTo(new DepositOfAnAccount.Protected(NzdOf(1830.48m), NzdOf(0.18m))));
        Assert.That(view.Total, Is.EqualTo(NzdOf(1830.66m)));
    }

    /// <summary>
    /// R4. In a day 50.00 earns 0.005, 250.00 earns 0.025 and 5.00 earns 0.0005: the first two end in half a cent, which another mode of rounding would take down.
    /// </summary>
    [Test]
    public async Task The_interest_of_an_account_in_the_view_is_what_an_interest_payment_then_pays()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        var accounts = new[] { await AccountOf(customer, 50m), await AccountOf(customer, 250m), await AccountOf(customer, 5m) };
        await CloseUpTo(Day(2));

        var viewed = (await ViewOf(customer)).Accounts.Select(its => ((DepositOfAnAccount.Protected)its.Deposit).Interest).ToList();
        var paid = new List<Money>();
        foreach (var account in accounts)
        {
            await PayOffCycle(account);
            paid.Add((await PaymentsOf(account)).SingleOrDefault()?.Amount ?? NzdOf(0m));
        }

        Assert.That(viewed, Is.EqualTo(new[] { NzdOf(0.01m), NzdOf(0.03m), NzdOf(0m) }));
        Assert.That(paid, Is.EqualTo(viewed));
    }

    [Test]
    public async Task While_a_date_is_closing_the_date_of_each_account_says_how_far_it_is_accrued()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        foreach (var amount in new[] { 1000m, 2000m, 3000m })
        {
            await AccountOf(customer, amount);
        }

        await CloseUpTo(Day(2));
        await StartTheClose(Day(2));
        using var stop = new CancellationTokenSource();
        await Accruing(2, new AfterPages<Accruing>(1, stop.CancelAsync)).Accrue(Day(2), stop.Token, CancellationToken.None);

        var view = await ViewOf(customer);

        Assert.That(
            view.Accounts.Select(its => (its.Account.AccruedThrough, its.Account.Accrued)),
            Is.EqualTo(new[] { ((BusinessDate?)Day(2), Unrounded(0.2m)), (Day(2), Unrounded(0.4m)), (First, Unrounded(0.3m)) }));
    }

    [Test]
    public async Task In_a_picture_that_was_begun_before_a_transfer_the_views_have_the_totals_from_before_it()
    {
        await Start();
        var (one, two) = (await Customer("Aroha Ngata"), await Customer("Hemi Walker"));
        var (from, own, others) = (await AccountOf(one, 500m), await AccountOf(one, 100m), await AccountOf(two, 100m));

        var (view, page) = await Transactions().Picture(
            async (picture, token) =>
            {
                await Views().Read(picture, two, token);
                await Transfer(from, own, 50m);
                await Transfer(from, others, 200m);
                return (await Views().Read(picture, one, token), await Views().ReadAfter(picture, BeforeTheFirst, token));
            },
            CancellationToken.None);

        Assert.That(view?.View.Accounts.Select(its => its.Account.Balance), Is.EqualTo(new[] { NzdOf(500m), NzdOf(100m) }));
        Assert.That(page.Views.Select(its => its.Total), Is.EqualTo(new[] { NzdOf(600m), NzdOf(100m) }));
        Assert.That((await Views().ReadAfter(BeforeTheFirst, CancellationToken.None)).Views.Select(its => its.Total), Is.EqualTo(new[] { NzdOf(400m), NzdOf(300m) }), "a picture that was begun after them");
    }

    [Test]
    public async Task A_page_has_100_views_and_says_whether_there_are_more()
    {
        await Start();
        var customers = new List<CustomerNumber>();
        for (var at = 0; at < 130; at++)
        {
            customers.Add(await CustomerWithNoTaxData());
        }

        Task<ViewsOfCustomers> After(CustomerNumber after) => Views().ReadAfter(after, CancellationToken.None);
        var (first, second, moreThanAPage, justAPage) = (await After(BeforeTheFirst), await After(customers[99]), await After(customers[28]), await After(customers[29]));

        Assert.That((Numbers(first), first.More), Is.EqualTo((Numbers(customers[..100]), true)));
        Assert.That((Numbers(second), second.More), Is.EqualTo((Numbers(customers[100..]), false)));
        Assert.That((Numbers(moreThanAPage), moreThanAPage.More), Is.EqualTo((Numbers(customers[29..129]), true)), "101 are left");
        Assert.That((Numbers(justAPage), justAPage.More), Is.EqualTo((Numbers(customers[30..]), false)), "100 are left");

        // The core issues its numbers one after another, so the test sets the series on to have a number that nobody has between two customers.
        await AsTheOwner("UPDATE core.NumberSeries SET Taken = 200 WHERE Series = N'customer'");
        var next = await CustomerWithNoTaxData();
        Assert.That(Numbers(await After(CustomerNumber.Of("C100150"))), Is.EqualTo(next.Value));
    }

    [Test]
    public async Task The_interest_rows_are_read_in_lists_and_none_is_lost()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        foreach (var amount in new[] { 1000m, 2000m, 3000m, 4000m, 5000m })
        {
            await AccountOf(customer, amount);
        }

        await CloseUpTo(Day(2));
        var reading = new SingleCustomerViewReading(Transactions(), new CustomersWithAccountsReading(), new DepositorCompensationScheme()) { InterestRowsInAList = 2 };

        var read = await reading.Read(customer, CancellationToken.None);

        Assert.That(read?.View.Accounts.Select(its => its.Account.Accrued), Is.EqualTo(new[] { 0.1m, 0.2m, 0.3m, 0.4m, 0.5m }.Select(Unrounded)));
    }

    [Test]
    public async Task A_view_waits_for_no_posting_and_gives_the_balance_from_before_it()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        var account = await AccountOf(customer, 500m);
        Task<PostingId> credit;
        await using (var held = await HeldTable.Take(Database, "core.PostingLine"))
        {
            // It holds the lock on the account, and has not written its lines.
            credit = Credit(account, 100m);
            await held.UntilWaiting(credit);

            var its = await Views(lockTimeout: Brief).Read(customer, CancellationToken.None);
            var page = await Views(lockTimeout: Brief).ReadAfter(BeforeTheFirst, CancellationToken.None);

            Assert.That((its?.View.Total, page.Views.SingleOrDefault()?.Total), Is.EqualTo((NzdOf(500m), NzdOf(500m))));
        }

        await credit;
        Assert.That((await ViewOf(customer)).Total, Is.EqualTo(NzdOf(600m)));
    }

    [Test]
    public async Task A_close_goes_through_while_a_picture_of_the_views_is_held_open()
    {
        await Start();
        var customer = await Customer("Aroha Ngata");
        await AccountOf(customer, 1000m);

        var (before, after) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await Views().ReadAfter(picture, BeforeTheFirst, token);
                await CloseUpTo(Day(2));
                return (first, await Views().ReadAfter(picture, BeforeTheFirst, token));
            },
            CancellationToken.None);

        Assert.That(new[] { before, after }.Select(page => page.Views.SingleOrDefault()?.Total), Is.EqualTo(new[] { NzdOf(1000m), NzdOf(1000m) }));
        Assert.That((await ViewOf(customer)).Total, Is.EqualTo(NzdOf(1000.10m)));
    }

    private SingleCustomerViewReading Views(IProtectionRule? rule = null, TimeSpan? lockTimeout = null) => Database.SingleCustomerViews(rule, lockTimeout);

    private async Task<SingleCustomerView> ViewOf(CustomerNumber customer)
    {
        var read = await Views().Read(customer, CancellationToken.None);
        Assert.That(read, Is.Not.Null, "the customer has a view");
        return read!.View;
    }

    private async Task<string> SumsOf(CustomerNumber customer) => Sums(await ViewOf(customer));

    private static string Numbers(ViewsOfCustomers page) => Numbers(page.Views.Select(view => view.Customer));

    private static string Numbers(IEnumerable<CustomerNumber> customers) => string.Join(' ', customers);

    private Task<CustomerNumber> Customer(string name, CustomerKind kind = CustomerKind.Person) => Database.OpenCustomer(new CustomerContent(kind, CustomerName.Of(name)), Clock);

    /// <summary>A product in USD that pays 1.825 on every balance.</summary>
    private Task<ProductCode> Susd() =>
        Database.OpenProduct(Usd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of(Tier.Of(Money.Zero(Usd), AnnualRate.Of(1.825m))), clock: Clock);

    private async Task<AccountNumber> DollarsOf(CustomerNumber customer, decimal amount, ProductCode product)
    {
        var account = await Database.OpenAccount(product, customer, Clock);
        await Credit(account, Money.Of(amount, Usd), await Database.OpenGlAccount(GlAccountType.Asset, Usd, clock: Clock));
        return account;
    }

    /// <summary>The number of rows of every table of the new core, by its name.</summary>
    private async Task<IReadOnlyList<string>> RowsOfEveryTable()
    {
        await using var connection = new SqlConnection(Database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT CONCAT(its.name, N': ', SUM(part.rows)) FROM sys.tables AS its INNER JOIN sys.partitions AS part ON part.object_id = its.object_id AND part.index_id IN (0, 1) " +
            "WHERE its.schema_id = SCHEMA_ID(N'core') GROUP BY its.name ORDER BY its.name",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
