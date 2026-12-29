using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE6 R16 and R32, PE4 R30, PE5 R22 and PE7 R14: two months of business from a seed, with postings into the past, customers whose tax data changes, and accounts that
/// become dormant. After every close the accrual and the adjusted days of each past day add up to the day's interest by the books as they stand, each account has
/// its state and the date since which it is unused, and every interest payment has its tax, by a calculation that shares nothing with the code of the bank.
/// After the last close the single customer view of every customer is held to such a calculation too.
/// </summary>
public sealed class TwoMonthsTests : InterestFixture
{
    /// <summary>The business dates of November and December. The one after them, 2027-01-01, pays the interest of December.</summary>
    private const int Dates = 61;

    /// <summary>The day from which other rates hold: 2026-12-10.</summary>
    private const int Change = 40;

    /// <summary>The dormancy period of the product that sets one, in days.</summary>
    private const int DormancyDays = 7;

    /// <summary>The rates of the products before and after the change: from how many cents each holds, and thousandths of a percent.</summary>
    private static readonly (long From, long Rate)[][] Before = [[(0, 3_650)], [(0, 1_825), (1_000_000, 3_650), (5_000_000, 5_475)], [(0, 3_650)], [(0, 3_650)]];
    private static readonly (long From, long Rate)[][] After = [[(0, 2_920)], [(0, 1_460), (1_000_000, 4_015), (5_000_000, 5_110)], [(0, 4_745)], [(0, 1_825)]];

    /// <summary>The places of the products in the two lists.</summary>
    private const int Savings = 0;
    private const int Tiered = 1;
    private const int OfTheTests = 2;
    private const int Quiet = 3;

    private static readonly Currency Usd = Currency.FromCode("USD");

    private readonly List<OwnAccount> _accounts = [];
    private readonly List<OwnProduct> _products = [];

    private int _refusedDebits;
    private int _creditsOfTheDormant;

    [TestCase(20261101)]
    public async Task After_every_close_the_interest_of_each_past_day_is_by_the_books_as_they_stand(int seed)
    {
        await Start(more: Usd);
        var (random, ofTheTax, ofTheQuiet) = (new Random(seed), new Random(seed + 1), new Random(seed + 2));
        _products.AddRange(
        [
            new(Snzd, Before[Savings]), new(await Product(TiersInMoney(Before[Tiered])), Before[Tiered]),
            new(await ProductWithTheDayCountOfTheTests(), Before[OfTheTests], hasTheDayCountOfTheTests: true),
            new(await Product(TiersInMoney(Before[Quiet]), dormancyPeriod: DormancyPeriod.Of(DormancyDays)), Before[Quiet], DormancyDays),
        ]);
        foreach (var product in new[] { Savings, Savings, Tiered, Tiered, OfTheTests, OfTheTests, Quiet, Quiet, Quiet })
        {
            // Half of the customers are persons, and half are organisations.
            var kind = _accounts.Count % 2 == 0 ? CustomerKind.Person : CustomerKind.Organisation;
            var customer = await CustomerWithNoTaxData(kind);
            _accounts.Add(new OwnAccount(await Database.OpenAccount(_products[product].Code, customer, Clock), _products[product], new OwnCustomer(customer, kind)));
        }

        // Three of the customers have one account more, which earns nothing and is left alone. Two are in USD: a protection rule of another currency has something
        // to protect. One is in NZD, and takes its customer above the limit of the hosts' rule.
        var dollars = await Database.OpenProduct(Usd, clock: Clock);
        var cashInUsd = await Database.OpenGlAccount(GlAccountType.Asset, Usd, clock: Clock);
        await Credit(await Database.OpenAccount(dollars, _accounts[0].Customer.Number, Clock), Money.Of(300m, Usd), cashInUsd);
        await Credit(await Database.OpenAccount(dollars, _accounts[1].Customer.Number, Clock), Money.Of(750m, Usd), cashInUsd);
        await Credit(await Database.OpenAccount(await Database.OpenProduct(Nzd, clock: Clock), _accounts[2].Customer.Number, Clock), 120_000m);

        for (var date = 1; date <= Dates + 1; date++)
        {
            if (date <= Dates)
            {
                await DoBusiness(random, _accounts.FindAll(account => account.Product != _products[Quiet]), random.Next(1, 6), date);
                await DoBusiness(ofTheQuiet, _accounts.FindAll(account => account.Product == _products[Quiet]), ofTheQuiet.Next(3) == 0 ? 1 : 0, date);
                await UseTheDormant(ofTheQuiet, date);
                await ChangeTaxData(ofTheTax, date);
            }

            if (date == Change - 3)
            {
                for (var product = 0; product < _products.Count; product++)
                {
                    await ChangeRates(_products[product].Code, Day(Change), TiersInMoney(After[product]));
                    _products[product].ChangesRates(Change, After[product]);
                }
            }

            foreach (var account in Day(date).ToDateOnly().Day == 1 ? _accounts : [])
            {
                account.IsPaid(date);
            }

            await CloseWithTheDayCountOfTheTests(date);

            Assert.That(await PastDaysOf(_accounts), Is.EqualTo(_accounts.SelectMany(account => account.DaysAsTheBooksStand(date))), $"after the close of {Day(date)}");
            foreach (var account in _accounts)
            {
                Assert.That(
                    (await StateOf(account.Number), await UnusedSinceOf(account.Number)),
                    Is.EqualTo((account.IsDormant ? AccountState.Dormant : AccountState.Open, Day(account.UnusedSince))),
                    $"{account.Number} after the close of {Day(date)}");
            }
        }

        foreach (var account in _accounts)
        {
            Assert.That(await PaidTo(account.Number), Is.EqualTo(account.Paid));
            Assert.That(await WithheldFrom(account.Number), Is.EqualTo(account.Withheld));
            Assert.That((await Kept(account.Number), await AccruedOf(account.Number)), Is.EqualTo((account.Balance / 100m, Text(account.Accrued(Dates + 1)))));
        }

        Assert.That((await Compare()).Agrees, Is.True);
        var views = await TheViewsAreThoseOfTheTest(null, new OwnViews.Scheme("NZD", 10_000_000, InterestCounts: true, "foreignCurrency"));
        var byFlat = await TheViewsAreThoseOfTheTest(new FlatProtectionRule(), new OwnViews.Scheme("USD", 50_000, InterestCounts: false, "notUsd"));

        // What the seed drew has what the rules are about.
        Assert.That(views.Count(view => view.Excess > NzdOf(0m)), Is.EqualTo(1), "a customer above the limit");
        Assert.That(views.Count(view => view.Excess == NzdOf(0m) && view.Total > NzdOf(0m)), Is.GreaterThanOrEqualTo(1), "a customer within the limit");
        Assert.That(views.SelectMany(view => view.Accounts).Count(its => its.Account.State == AccountState.Dormant), Is.GreaterThanOrEqualTo(1), "a dormant account in a view");
        Assert.That(byFlat.Select(view => view.Excess.Amount).Where(excess => excess > 0m), Is.EqualTo(new[] { 250m }));
        Assert.That(_accounts.Sum(account => account.TimesMadeDormant), Is.GreaterThanOrEqualTo(6));
        Assert.That(_accounts.Sum(account => account.TimesOpenedAgain), Is.GreaterThanOrEqualTo(3));
        Assert.That((_refusedDebits, _creditsOfTheDormant), Is.GreaterThanOrEqualTo((1, 1)));
        Assert.That(_accounts.Any(account => account is { TimesMadeDormant: > 0, Paid.Count: > 0 }), Is.True, "a dormant account earns");
        Assert.That(_accounts.Sum(account => account.Paid.Count), Is.GreaterThanOrEqualTo(8));
        Assert.That(_accounts.Sum(account => account.TimesPassedOver), Is.GreaterThanOrEqualTo(1), "an account that a posting of a first of a month took from");
        Assert.That(_accounts.SelectMany(account => account.Withheld).Select(its => its.Treatment).Distinct().Count(), Is.EqualTo(4), "each treatment");
        Assert.That(_accounts.Count(account => account.Withheld.Select(its => its.TaxData).Distinct().Count() > 1), Is.GreaterThanOrEqualTo(2), "customers whose tax data changed between two interest payments");
        Assert.That(_accounts.SelectMany(account => account.Postings).Count(posting => posting.Reverses), Is.GreaterThanOrEqualTo(10));
        Assert.That(_accounts.SelectMany(account => account.Postings).Count(posting => posting.Value < posting.Booked && posting.Cents < 0), Is.GreaterThanOrEqualTo(10));
    }

    /// <summary>Holds the view of every customer by a protection rule to that of the test's own, and the sum of the principals to what the bank owes on its accounts in the currency of the scheme.</summary>
    /// <param name="rule">The protection rule. None is that of the hosts.</param>
    /// <param name="scheme">What the test says of the scheme.</param>
    private async Task<IReadOnlyList<SingleCustomerView>> TheViewsAreThoseOfTheTest(IProtectionRule? rule, OwnViews.Scheme scheme)
    {
        var (views, after) = (new List<SingleCustomerView>(), CustomerNumber.Of("C000000"));
        for (var more = true; more;)
        {
            var page = await Database.SingleCustomerViews(rule).ReadAfter(after, CancellationToken.None);
            views.AddRange(page.Views);
            (more, after) = (page.More, page.Views[^1].Customer);
        }

        Assert.That(views.Select(OwnViews.Of), Is.EqualTo(await OwnViews.Of(Database, scheme)), $"by the rule of the limit {scheme.Limit} {scheme.Currency}");
        var principals = views.SelectMany(view => view.Accounts).Select(its => its.Deposit).OfType<DepositOfAnAccount.Protected>().Sum(deposit => deposit.Principal.Amount);
        await using var connection = new SqlConnection(Database.Core);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COALESCE(SUM(KeptBalance), 0), (SELECT COUNT(*) FROM core.Customer) FROM core.AccountBalance WHERE Currency = @currency AND AccountState <> N'closed' AND KeptBalance > 0", connection);
        command.Parameters.AddWithValue("@currency", scheme.Currency);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        Assert.That((principals, views.Count), Is.EqualTo((reader.GetDecimal(0), reader.GetInt32(1))));
        return views;
    }

    /// <summary>Draws so many postings to some of the accounts on a business date, and makes them.</summary>
    private async Task DoBusiness(Random random, List<OwnAccount> accounts, int postings, int date)
    {
        for (var left = postings; left > 0; left--)
        {
            var account = accounts[random.Next(accounts.Count)];
            var valueDate = Math.Max(1, date - random.Next(1, 41));
            var cents = random.NextInt64(1, account.Product == _products[Tiered] ? 3_000_000 : 400_000);
            switch (random.Next(10))
            {
                case 0 or 1 or 2:
                    account.Uses(new(await Credit(account.Number, cents / 100m), date, date, cents));
                    break;
                case 3 or 4 or 5 when valueDate < date:
                    account.Uses(new(await Credit(account.Number, cents / 100m, Day(valueDate)), date, valueDate, cents));
                    break;
                case 6 when account.Balance > 1:
                    cents = random.NextInt64(1, account.Balance);
                    await DebitUnlessDormant(account, cents, date, date);
                    break;
                case 7 when account.Balance > 1 && valueDate < date:
                    cents = random.NextInt64(1, account.Balance);
                    await DebitUnlessDormant(account, cents, date, valueDate);
                    break;
                case 8 or 9 when account.Postings.Where(posting => posting is { Id: not null, Reverses: false, IsReversed: false }).ToList() is { Count: > 0 } all:
                    var reversed = all[random.Next(all.Count)];
                    reversed.IsReversed = true;
                    account.Postings.Add(new(await Reverse(reversed.Id!), date, reversed.Value, -reversed.Cents) { Reverses = true });
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Debits an account, or is refused when it is dormant.</summary>
    private async Task DebitUnlessDormant(OwnAccount account, long cents, int date, int valueDate)
    {
        BusinessDate? from = valueDate == date ? null : Day(valueDate);
        if (!account.IsDormant)
        {
            account.Uses(new(await Debit(account.Number, cents / 100m, from), date, valueDate, -cents));
            return;
        }

        Assert.That(
            await AskForADebit(account.Number, cents / 100m, from),
            Is.EqualTo(new AccountPostingOutcome.Refused(new AccountPostingRefusal.AccountDormant(account.Number))));
        _refusedDebits++;
    }

    /// <summary>Draws, for each account that is dormant, whether an operator makes it open again on a business date, and whether it is credited.</summary>
    private async Task UseTheDormant(Random random, int date)
    {
        foreach (var account in _accounts.FindAll(account => account.IsDormant))
        {
            switch (random.Next(8))
            {
                case 0:
                    await ChangeState(account.Number, AccountState.Open);
                    account.IsOpenedAgain(date);
                    break;
                case 1:
                    account.Uses(new(await Credit(account.Number, 12.34m), date, date, 1_234));
                    _creditsOfTheDormant++;
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Draws whether a customer gives other tax data on a business date.</summary>
    private async Task ChangeTaxData(Random random, int date)
    {
        if (random.Next(4) != 0)
        {
            return;
        }

        await GiveOtherTaxData(random, _accounts[random.Next(_accounts.Count)].Customer, date);
    }

    /// <summary>Closes a business date as a run of EOD does, with the day counts of a core that knows that of the tests.</summary>
    private async Task CloseWithTheDayCountOfTheTests(int day)
    {
        var date = Day(day);
        await StartTheClose(date);
        Assert.That(await Paying(dayCounts: WithThatOfTheTests).Pay(date, CancellationToken.None, CancellationToken.None), Is.InstanceOf<PayOutcome.Paid>());
        Assert.That(await Accruing(dayCounts: WithThatOfTheTests).Accrue(date, CancellationToken.None, CancellationToken.None), Is.EqualTo(new AccrueOutcome.Accrued(_accounts.Count)));
        Assert.That(
            await Adjusting(dayCounts: WithThatOfTheTests).Adjust(date, CancellationToken.None, CancellationToken.None),
            Is.EqualTo(new AdjustOutcome.Adjusted(_accounts.Count(account => account.Postings.Any(posting => posting.Booked == day && posting.Value < day)))));
        var due = _accounts.FindAll(account => account.IsDue(day));
        Assert.That(await MakeDormant(date), Is.EqualTo(new MakeDormantOutcome.MadeDormant(due.Count)));
        due.ForEach(account => account.IsMadeDormant());
        await EndTheClose(date);
    }
}
