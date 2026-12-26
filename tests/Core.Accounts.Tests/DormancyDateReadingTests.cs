using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE5 R14: the read of an account with its dormancy date.</summary>
public sealed class DormancyDateReadingTests : RestraintFixture
{
    [Test]
    public async Task An_open_account_whose_product_sets_a_period_has_a_dormancy_date()
    {
        await InNovember();
        var account = await UnderAPeriodOf(365);

        var read = await Read(account);

        Assert.That(read?.DormancyDate, Is.EqualTo(BusinessDate.Of(2027, 11, 1)));
        Assert.That(read?.Account, Is.EqualTo(await ReadAccount(account)));
    }

    [Test]
    public async Task A_use_moves_the_dormancy_date()
    {
        await InNovember();
        var account = await UnderAPeriodOf(365);
        await OnDate(November(20));

        await Posted(Credit(account, NzdOf(100m), await Cash()));

        Assert.That((await Read(account))?.DormancyDate, Is.EqualTo(BusinessDate.Of(2027, 11, 20)));
    }

    [Test]
    public async Task An_account_that_is_not_open_and_one_whose_product_sets_no_period_have_none()
    {
        await InNovember();
        var (dormant, closed, without) = (await UnderAPeriodOf(365), await UnderAPeriodOf(365), await NewAccount());
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(dormant, AccountState.Dormant));
        await Changed(AccountState.Open, AccountState.Closed, ChangeState(closed, AccountState.Closed));

        foreach (var account in new[] { dormant, closed, without })
        {
            var read = await Read(account);
            Assert.That((read?.Account.Number, read?.DormancyDate), Is.EqualTo((account, (BusinessDate?)null)));
        }
    }

    [Test]
    public async Task An_account_with_no_product_has_none_and_a_number_that_no_account_has_reads_none()
    {
        await InFastForward();
        var ofCl = await AnAccountOfCl(await Customer(), await Deposits(), NewRequest());

        var read = await Read(ofCl);

        Assert.That((read?.Account.Number, read?.Account.Product, read?.DormancyDate), Is.EqualTo((ofCl, (Products.Domain.ProductCode?)null, (BusinessDate?)null)));
        Assert.That(await Read(Rule.Read("99-0001-0500007-000")!), Is.Null);
    }

    [Test]
    public async Task An_account_that_is_due_and_whose_date_has_not_closed_yet_has_a_dormancy_date_that_is_not_after_the_business_date()
    {
        await InNovember();
        var account = await UnderAPeriodOf(3);

        await OnDate(November(4));

        var read = await Read(account);
        Assert.That((read?.Account.Balance.State, read?.DormancyDate), Is.EqualTo((AccountState.Open, November(4))));
        Assert.That(read?.DormancyDate, Is.LessThanOrEqualTo(BusinessDateNow));
    }

    private Task<AccountWithDormancyDate?> Read(AccountNumber number) =>
        new AccountWithDormancyDateReading(new AccountReading(AccountsStore.Contexts(Database.Core)), new ProductReading(ProductsStore.Contexts(Database.Core)))
            .Read(number, CancellationToken.None);
}
