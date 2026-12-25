using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE1 R16 to R18: what an account under a product is to the rest of the core, and an account of CL, which has none.</summary>
public sealed class AccountsUnderProductsTests : AccountPostingFixture
{
    [Test]
    public async Task An_account_under_a_savings_product_is_posted_to_and_earns_nothing_by_it()
    {
        await OnTheSharedDatabase();
        var (account, cash) = (await Account(new AccountContent(await Customer(), await Savings())), await Cash());

        await Posted(Credit(account, NzdOf(500m), cash));
        await Posted(Debit(account, NzdOf(120.50m), cash));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(379.50m), 2)));
    }

    [Test]
    public async Task An_account_of_CL_has_no_product_and_is_posted_to_as_before()
    {
        await InFastForward();
        var (customer, deposits, cash) = (await Customer(), await Deposits(), await Cash());

        var account = await AnAccountOfCl(customer, deposits, NewRequest());

        var read = await ReadAccount(account);
        Assert.That((read?.Customer, read?.Product, read?.Currency, read?.GlAccount), Is.EqualTo((customer, (Products.Domain.ProductCode?)null, Nzd, deposits)));
        var listed = (await new CustomerReading(AccountsStore.Contexts(Database.Core)).Read(customer, CancellationToken.None))?.Accounts;
        Assert.That(listed, Is.EqualTo(new[] { new AccountOfCustomer(account, null, Nzd, First) }));

        await Posted(Credit(account, NzdOf(100m), cash));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(100m), 1)));
    }

    [Test]
    public async Task The_request_id_of_an_account_of_CL_is_reused_by_every_request()
    {
        await InFastForward();
        var (customer, deposits, request) = (await Customer(), await Deposits(), NewRequest());
        await AnAccountOfCl(customer, deposits, request);

        Assert.That(await OpenAccount(request, new AccountContent(customer, await Product(under: deposits))), Is.EqualTo(new OpenAccountOutcome.RequestIdReused()));

        Assert.That(await AccountRows(request), Has.Count.EqualTo(1));
        Assert.That(await Count(NumberSeries.Account), Is.Zero);
    }
}
