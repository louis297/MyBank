using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R30 to R32: the layers <c>records</c>, <c>trial-balance</c> and <c>accrued-interest</c>, as domain code.</summary>
public sealed class RecordsAndBalancesTests : LayerFixture
{
    [Test]
    public async Task Each_record_of_the_small_package_is_in_the_core_as_the_package_has_it()
    {
        var package = await Read();

        var layer = RecordsLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(layer.Compared.Select(its => (its.Of, its.InThePackage, its.InTheCore, its.Differing.Count)), Is.EqualTo(new[] { ("customers", 6, 6, 0), ("accounts", 10, 10, 0) }));
        Assert.That((layer.Name, layer.FirstSide, layer.Passes, layer.Figures.Count), Is.EqualTo(("records", "package", true, 0)));
    }

    private static IEnumerable<TestCaseData> Customers()
    {
        yield return Of("another kind", "kind", customer => customer with { Content = customer.Content with { Kind = CustomerKind.Organisation } });
        yield return Of("another name", "name", customer => customer with { Content = customer.Content with { Name = CustomerName.Of("David Whyte") } });
        yield return Of("another chosen rate", "taxData", customer => customer with { TaxData = customer.TaxData! with { ChosenRate = null } });
        yield return Of("exempt", "taxData", customer => customer with { TaxData = customer.TaxData! with { Exempt = true } });
        yield return Of("no tax data", "taxData", customer => customer with { TaxData = null });
        yield return Of("a name and tax data", "name, taxData", customer => customer with { Content = customer.Content with { Name = CustomerName.Of("David Whyte") }, TaxData = null });

        static TestCaseData Of(string name, string words, Func<CoreCustomer, CoreCustomer> change) => new TestCaseData(words, change).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(Customers))]
    public async Task A_customer_that_the_core_holds_otherwise_is_listed_with_a_word_for_each_thing(string words, object change)
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);

        var layer = RecordsLayer.Of(package, whole with { Customers = [((Func<CoreCustomer, CoreCustomer>)change)(whole.Customers[0]), .. whole.Customers.Skip(1)] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[] { $"customer C000001 {words}" }));
        Assert.That((layer.Passes, layer.Differing), Is.EqualTo((false, 1)));
    }

    [Test]
    public async Task Tax_data_in_the_core_beside_none_in_the_package_differs()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);

        var layer = RecordsLayer.Of(package, whole with { Customers = [.. whole.Customers.Take(5), whole.Customers[5] with { TaxData = TaxData.Nothing }] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[] { "customer C000006 taxData" }));
    }

    private static IEnumerable<TestCaseData> Accounts()
    {
        yield return Of("another customer", "customer", account => account with { Customer = CustomerNumber.Of("C000002") });
        yield return Of("another product", "product", account => account with { Product = ProductCode.Of("OTHER") });
        yield return Of("another first opening day", "firstOpened", account => account with { FirstOpenedOn = account.FirstOpenedOn.AddDays(1) });
        yield return Of("another day of the last use", "unusedSince", account => account with { UnusedSince = account.UnusedSince.AddDays(1) });
        yield return Of("another balance", "balance 801.69 802.69", account => account with { Balance = account.Balance + Money.Of(1m, account.Currency) });
        yield return Of("a hold less", "onHold 35.5 25, holds", account => account with { Holds = [account.Holds[0]], OnHold = account.Holds[0].Money });
        yield return Of("the holds in another order", "holds", account => account with { Holds = [account.Holds[1], account.Holds[0]] });
        yield return Of("a hold with another reason", "holds", account => account with { Holds = [account.Holds[0], new HoldToTakeOn(account.Holds[1].Money, StatedReason.Of("Another"))] });
        yield return Of("an account freeze", "freeze", account => account with { Freeze = new AccountFreezeToTakeOn(FreezeBlocks.Debits, StatedReason.Of("Another")) });
        yield return Of("dormant", "state", account => account with { State = AccountState.Dormant });

        static TestCaseData Of(string name, string words, Func<CoreAccount, CoreAccount> change) => new TestCaseData(words, change).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(Accounts))]
    public async Task An_account_that_the_core_holds_otherwise_is_listed_with_a_word_for_each_thing(string words, object change)
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);

        var layer = RecordsLayer.Of(package, whole with { Accounts = [((Func<CoreAccount, CoreAccount>)change)(whole.Accounts[0]), .. whole.Accounts.Skip(1)] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[] { $"account {SmallPackage.Used} {words}" }));
        Assert.That((layer.Passes, layer.Differing), Is.EqualTo((false, 1)));
    }

    [Test]
    public async Task An_account_freeze_that_was_lifted_or_blocks_something_else_differs()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var accounts = whole.Accounts.ToDictionary(account => account.Number.Value);
        accounts[SmallPackage.FrozenForDebits] = accounts[SmallPackage.FrozenForDebits] with { Freeze = null };
        accounts[SmallPackage.Frozen] = accounts[SmallPackage.Frozen] with { Freeze = accounts[SmallPackage.Frozen].Freeze! with { Blocks = FreezeBlocks.Debits } };

        var layer = RecordsLayer.Of(package, whole with { Accounts = [.. accounts.Values] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[] { $"account {SmallPackage.FrozenForDebits} freeze", $"account {SmallPackage.Frozen} freeze" }));
    }

    [Test]
    public async Task A_record_that_is_on_one_side_alone_is_missing_or_extra_and_nothing_else_is_said_of_it()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var (customer, account) = (whole.Customers[2] with { Number = CustomerNumber.Of("C000009") }, whole.Accounts[1] with { Number = Rule("99-0001-0000053-002") });

        var layer = RecordsLayer.Of(package, whole with { Customers = [.. whole.Customers.Skip(1), customer], Accounts = [.. whole.Accounts.Skip(1), account] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[]
        {
            "customer C000001 missing", "customer C000009 extra", $"account {SmallPackage.Used} missing", "account 99-0001-0000053-002 extra",
        }));
        Assert.That(layer.Differing, Is.EqualTo(4));
    }

    /// <summary>The one layer that finds two balances that were exchanged: the migration transit account is at zero, and every sum is right.</summary>
    [Test]
    public async Task Two_balances_that_were_exchanged_are_found_by_this_layer_alone()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var accounts = whole.Accounts.ToDictionary(account => account.Number.Value);
        var (one, other) = (accounts[SmallPackage.RoundsDown], accounts[SmallPackage.OfTheExempt]);
        (accounts[SmallPackage.RoundsDown], accounts[SmallPackage.OfTheExempt]) = (one with { Balance = other.Balance }, other with { Balance = one.Balance });
        var exchanged = whole with { Accounts = [.. accounts.Values] };

        Assert.That(TextOfRecords(RecordsLayer.Of(package, exchanged)), Is.EqualTo(new[] { $"account {SmallPackage.RoundsDown} balance 250 42.42", $"account {SmallPackage.OfTheExempt} balance 42.42 250" }));
        Layer[] others = [CountsLayer.Of(package, exchanged), TotalsLayer.Of(package, exchanged), TrialBalanceLayer.Of(package, exchanged), AccruedInterestLayer.Of(package, exchanged)];
        Assert.That(others.All(layer => layer.Passes), Is.True);
    }

    [Test]
    public async Task Each_balance_of_the_small_package_agrees_with_the_trial_balance_of_the_core()
    {
        var package = await Read();

        var layer = TrialBalanceLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer), Is.EqualTo(new[]
        {
            "gl 1010-NZD debit | 122093.29 | - | 122093.29 | agrees",
            "gl 1010-USD debit | 30585 | - | 30585 | agrees",
            "gl 2020-NZD credit | 0 | opening-accrued-interest 314.7 | 314.7 | agrees",
            "gl 2020-USD credit | 0 | opening-accrued-interest 0.15 | 0.15 | agrees",
            "gl 2030-NZD credit | 0.47 | - | 0.47 | agrees",
            "gl 2030-USD credit | 0 | - | 0 | agrees",
            "gl 5010-NZD debit | 2.66 | opening-accrued-interest 314.7 | 317.36 | agrees",
            "gl 5010-USD debit | 0.25 | opening-accrued-interest 0.15 | 0.4 | agrees",
            "deposits NZD | 122095.48 | - | 122095.48 | agrees",
            "deposits USD | 30585.25 | - | 30585.25 | agrees",
            "left-out NZD | 0.87 | - | 0.87 | agrees",
            "left-out USD | 0 | - | 0 | agrees",
            "transit NZD 1090-NZD | 0 | - | 0 | agrees",
            "transit USD 1090-USD | 0 | - | 0 | agrees",
            "debits NZD | 122095.95 | opening-accrued-interest 314.7 | 122410.65 | agrees",
            "debits USD | 30585.25 | opening-accrued-interest 0.15 | 30585.4 | agrees",
            "credits NZD | 122095.95 | opening-accrued-interest 314.7 | 122410.65 | agrees",
            "credits USD | 30585.25 | opening-accrued-interest 0.15 | 30585.4 | agrees",
        }));
        Assert.That((layer.Name, layer.FirstSide, layer.Passes, layer.Compared.Count), Is.EqualTo(("trial-balance", "control-totals", true, 0)));
    }

    [Test]
    public async Task A_balance_that_lies_on_the_other_side_than_the_control_total_is_below_zero()
    {
        var package = await Read();

        var layer = TrialBalanceLayer.Of(package, CoreThatHolds.Of(package, ("2030-NZD", 1m), ("1010-NZD", -1m)));

        Assert.That(TextOf(layer, "gl 2030-NZD credit"), Is.EqualTo("gl 2030-NZD credit | 0.47 | - | -0.53 | differs -1"));
        Assert.That(TextOf(layer, "gl 1010-NZD debit"), Is.EqualTo("gl 1010-NZD debit | 122093.29 | - | 122092.29 | differs -1"));
    }

    [Test]
    public async Task An_interest_payable_that_the_control_totals_name_has_their_amount_and_the_opening_accrued_interest()
    {
        var written = SmallPackage.Write();
        written.Gl.AddRange([("2020-NZD", "credit", "5.00")]);
        var package = await Read(written);

        var layer = TrialBalanceLayer.Of(package, CoreThatHolds.Of(package, ("1010-NZD", 5m), ("2020-NZD", -5m)));

        Assert.That(TextOf(layer, "gl 2020-NZD credit"), Is.EqualTo("gl 2020-NZD credit | 5 | opening-accrued-interest 314.7 | 319.7 | agrees"));
    }

    [Test]
    public async Task A_gl_account_that_the_chart_lacks_differs_and_has_no_side_in_the_core()
    {
        var written = SmallPackage.Write();
        written.Gl.Add(("3000-NZD", "credit", "0.00"));
        var package = await Read(written);

        var layer = TrialBalanceLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer, "gl 3000-NZD credit"), Is.EqualTo("gl 3000-NZD credit | 0 | - | none | differs none"));
        Assert.That((layer.Passes, layer.Differing), Is.EqualTo((false, 1)));
    }

    /// <summary>R20 and R31: what is missing from a package stands on the migration transit account, and one side of the trial balance says by how much.</summary>
    [Test]
    public async Task What_a_package_lacks_stands_on_the_migration_transit_account()
    {
        var package = await Read();
        var without = package with { GlBalances = [.. package.GlBalances.Where(balance => balance.GlAccount.Value != "2030-NZD")] };

        var layer = TrialBalanceLayer.Of(without, CoreThatHolds.Of(without));

        Assert.That(TextOf(layer).Where(figure => !figure.EndsWith("agrees", StringComparison.Ordinal)), Is.EqualTo(new[]
        {
            "gl 2030-NZD credit | 0.47 | - | 0 | differs -0.47",
            "transit NZD 1090-NZD | 0 | - | -0.47 | differs -0.47",
            "debits NZD | 122095.95 | opening-accrued-interest 314.7 | 122410.18 | differs -0.47",
            "credits NZD | 122095.95 | opening-accrued-interest 314.7 | 122410.18 | differs -0.47",
        }));
    }

    [Test]
    public async Task What_each_account_had_earned_agrees_and_so_does_the_sum()
    {
        var package = await Read();

        var layer = AccruedInterestLayer.Of(package, CoreThatHolds.Of(package));

        Assert.That(TextOf(layer), Is.EqualTo(new[]
        {
            "interest NZD | 316.23856789 | CR2 -1.53 | 314.70856789 | agrees",
            "interest USD | 0.14845678 | CR2 0 | 0.14845678 | agrees",
        }));
        Assert.That(layer.Compared.Select(its => (its.Of, its.InThePackage, its.InTheCore, its.Differing.Count)), Is.EqualTo(new[] { ("interest", 10, 10, 0) }));
        Assert.That((layer.Name, layer.FirstSide, layer.Passes), Is.EqualTo(("accrued-interest", "package+control-totals", true)));
    }

    [Test]
    public async Task An_opening_accrued_interest_that_is_another_or_is_not_there_is_listed_with_both_figures()
    {
        var package = await Read();
        var whole = CoreThatHolds.Of(package);
        var accounts = whole.Accounts.ToDictionary(account => account.Number.Value);
        accounts[SmallPackage.Used] = accounts[SmallPackage.Used] with { OpeningAccruedInterest = null };
        accounts[SmallPackage.Empty] = accounts[SmallPackage.Empty] with { OpeningAccruedInterest = null };
        accounts[SmallPackage.Last] = accounts[SmallPackage.Last] with
        {
            OpeningAccruedInterest = new CoreInterest(UnroundedAmount.FromCalculation(0.021m, Currency.FromCode("USD")), Money.Of(0.02m, Currency.FromCode("USD"))),
        };

        var layer = AccruedInterestLayer.Of(package, whole with { Accounts = [.. accounts.Values] });

        Assert.That(TextOfRecords(layer), Is.EqualTo(new[]
        {
            $"account {SmallPackage.Used} openingAccruedInterest 1.23456789 none", $"account {SmallPackage.Last} openingAccruedInterest 0.02 0.021",
        }), "an account that brought nothing needs no record");
        Assert.That(TextOf(layer).Select(figure => figure.Split(" | ")[^1]), Is.EqualTo(new[] { "differs -1.23456789", "differs 0.001" }));
        Assert.That(layer.Differing, Is.EqualTo(4));
    }

    private static AccountNumber Rule(string number) => NewZealandAccountNumberRule.OfTheNewCore.Read(number)!;
}
