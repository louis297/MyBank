using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Rates;
using MyBank.Migration.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using ProductRequestId = MyBank.Core.Products.Domain.RequestId;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R14: what a load needs to find in the core, and that it writes nothing while it does not.</summary>
public sealed class WhatALoadNeedsTests : LoadFixture
{
    private static readonly BankCalendar Calendar = new(FirstBusinessDate.Zone, EodStartTime.Midnight);

    [Test]
    public async Task A_core_that_has_what_the_package_needs_is_loaded_on_its_business_date()
    {
        await Make();

        Assert.That(await Load(), Is.Zero, Error);

        Assert.That(OutputLines[..4], Is.EqualTo(new[] { $"package {WrittenPackage.NameOf(Folder)}", "batch 1", "as-at 2026-12-05", "business-date 2026-12-06" }));
        Assert.That(Error, Is.Empty);
    }

    [Test]
    public async Task A_core_with_no_business_date_is_refused_and_told_which_it_needs()
    {
        await Make(new CoreToLoad { First = null });

        Assert.That(await Load(), Is.EqualTo(1));

        Assert.That(ErrorLines[0], Does.StartWith("business-date:").And.Contain("2026-12-05").And.Contain("2026-12-06"));
        Assert.That(await Counts(), Is.EqualTo("0 0 0 0"));
    }

    [TestCase(5)]
    [TestCase(7)]
    public async Task A_core_on_another_business_date_is_refused_with_both_dates(int day)
    {
        await Make(new CoreToLoad { First = BusinessDate.Of(2026, 12, day) });

        await IsRefused(line => line.StartsWith($"business-date: that of the core is 2026-12-0{day}.", StringComparison.Ordinal) && line.Contains("2026-12-06", StringComparison.Ordinal));
    }

    [Test]
    public async Task A_core_whose_date_is_closing_is_refused()
    {
        await Make();
        var closing = new BusinessDateClosing(LedgerStore.Transactions(Database.Core), Calendar, TimeProvider.System, NullLogger<BusinessDateClosing>.Instance);
        await closing.Start(CoreToLoad.LoadedOn, CancellationToken.None);

        await IsRefused(line => line.StartsWith("business-date: 2026-12-06 is closing", StringComparison.Ordinal));
    }

    private static IEnumerable<TestCaseData> Lacks()
    {
        yield return Of("a product that is not there", "product SNZD-OLD: the core has none", core => core.Products.Remove("SNZD-OLD"));
        yield return Of("a product in another currency", "product SNZD-OLD: the core has it in USD", core => core.Products["SNZD-OLD"] = new ProductToOpen("USD", (0m, 3.65m)));
        yield return Of("a product at another rate", "product SNZD-OLD: on 2026-12-06 the core does not pay 3.65", core => core.Products["SNZD-OLD"] = new ProductToOpen("NZD", (0m, 4.38m)));
        yield return Of("a product with two tiers", "product SNZD-OLD: on 2026-12-06 the core does not pay 3.65", core => core.Products["SNZD-OLD"] = new ProductToOpen("NZD", (0m, 3.65m), (1000m, 3.65m)));
        yield return Of("a product that pays none", "product SNZD-OLD: in the core it pays no interest", core => core.Products["SNZD-OLD"] = new ProductToOpen("NZD"));
        yield return Of(
            "interest under a product that pays none and has no rate", "product SNZD-OLD: in the core it pays no interest", core => core.Products["SNZD-OLD"] = new ProductToOpen("NZD"), package =>
            {
                package.Product("SNZD-OLD")["rate"] = null;
                foreach (var account in package.Records["accounts.jsonl"])
                {
                    account["openingAccruedInterest"] = (string)account["accountNumber"]! == SmallPackage.Used ? "0.01" : "0";
                }
            });

        yield return Of("a GL account that is not there", "gl-account 2040-NZD: the chart has none", core => core.Chart.Remove("2040-NZD"));
        yield return Of("a GL account of another type", "gl-account 2040-NZD: in the chart its type is", core => core.Chart["2040-NZD"] = new GlAccountToOpen(GlAccountType.Equity, "NZD"));
        yield return Of("a GL account in another currency", "gl-account 2040-NZD: in the chart it is in USD", core => core.Chart["2040-NZD"] = new GlAccountToOpen(GlAccountType.Liability, "USD"));
        yield return Of("a GL account with accounts under it", "gl-account 2040-NZD: accounts stand under it", core => core.Chart["2040-NZD"] = new GlAccountToOpen(GlAccountType.Liability, "NZD", HasSubledger: true));

        yield return Of("no transit account of USD", "currency USD:", variables: variables => variables.Remove("Migration__TransitAccounts__USD"));
        yield return Of("a transit account that is not there", "gl-account 1099-USD: the chart has none", variables: variables => variables["Migration__TransitAccounts__USD"] = "1099-USD");
        yield return Of("a transit account in another currency", "gl-account 1090-NZD: in the chart it is in NZD", variables: variables => variables["Migration__TransitAccounts__USD"] = "1090-NZD");
        yield return Of("a transit account with accounts under it", "gl-account 2010-USD: accounts stand under it", variables: variables => variables["Migration__TransitAccounts__USD"] = "2010-USD");
        yield return Of("a transit account that brings a balance", "gl-account 1010-USD: it is the migration transit account", variables: variables => variables["Migration__TransitAccounts__USD"] = "1010-USD");

        static TestCaseData Of(string name, string starts, Action<CoreToLoad>? core = null, Action<WrittenPackage>? package = null, Action<Dictionary<string, string?>>? variables = null) =>
            new TestCaseData(starts, core, package, variables).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(Lacks))]
    public async Task A_core_that_lacks_something_is_refused_and_told_what(
        string starts, Action<CoreToLoad>? changeCore, Action<WrittenPackage>? changePackage, Action<Dictionary<string, string?>>? changeVariables)
    {
        var (core, package) = (new CoreToLoad(), SmallPackage.Write());
        changeCore?.Invoke(core);
        changePackage?.Invoke(package);
        changeVariables?.Invoke(Variables);
        await Make(core);

        await IsRefused(line => line.StartsWith(starts, StringComparison.Ordinal), package);
    }

    [Test]
    public async Task Every_lack_is_listed()
    {
        var core = new CoreToLoad();
        core.Products.Clear();
        core.Chart.Remove("2040-NZD");
        await Make(core);

        Assert.That(await Load(), Is.EqualTo(1));

        Assert.That(ErrorLines.Select(line => line.Split(':')[0]), Is.EqualTo(new[] { "product SNZD-OLD", "product SUSD", "gl-account 2040-NZD" }));
    }

    [Test]
    public async Task A_rate_that_changes_on_a_later_date_does_not_stand_in_the_way()
    {
        await Make();
        var time = TimeProvider.System;
        var changing = new RateChanging(LedgerStore.Transactions(Database.Core), new BusinessDateTaking(Calendar, time), time, NullLogger<RateChanging>.Instance);
        var change = new RateChange(ProductCode.Of("SNZD-OLD"), CoreToLoad.LoadedOn.AddDays(1), CoreToLoad.TiersOf(Currency.FromCode("NZD"), (0m, 4.38m)));
        Assert.That(await changing.Change(ProductRequestId.Of("later"), change, AskedBy.Of("local"), CancellationToken.None), Is.InstanceOf<ChangeRatesOutcome.Changed>());

        Assert.That(await Load(), Is.Zero, Error);
    }

    [Test]
    public async Task A_currency_in_which_the_package_brings_no_money_needs_no_transit_account()
    {
        await Make();
        Variables.Remove("Migration__TransitAccounts__USD");
        var package = SmallPackage.Write();
        foreach (var account in package.Records["accounts.jsonl"].Where(account => (string?)account["currency"] == "USD"))
        {
            (account["balance"], account["holds"]) = ("0", new System.Text.Json.Nodes.JsonArray());
        }

        package.Records["gl-balances.jsonl"].RemoveAll(balance => (string?)balance["currency"] == "USD");

        Assert.That(await Load(package), Is.Zero, Error);
    }

    [Test]
    public async Task A_core_that_holds_a_customer_and_an_account_of_its_own_is_loaded()
    {
        await Make();
        await Database.OpenAccount(ProductCode.Of("SNZD-OLD"));

        Assert.That(await Load(), Is.Zero, Error);
    }

    /// <summary>The load exits with 1 and one line that is as the test says, and nothing of the package is in the core.</summary>
    private async Task IsRefused(Func<string, bool> isIt, WrittenPackage? package = null)
    {
        Assert.That(await Load(package), Is.EqualTo(1));
        Assert.That(ErrorLines, Has.Length.EqualTo(1), Error);
        Assert.That(isIt(ErrorLines[0]), Is.True, ErrorLines[0]);
        Assert.That(Output, Is.Empty);
        Assert.That(await Counts(), Is.EqualTo("0 0 0 0"));
    }
}
