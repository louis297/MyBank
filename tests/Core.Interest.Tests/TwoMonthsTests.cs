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

    private readonly List<Held> _accounts = [];

    private int _refusedDebits;
    private int _creditsOfTheDormant;

    [TestCase(20261101)]
    public async Task After_every_close_the_interest_of_each_past_day_is_by_the_books_as_they_stand(int seed)
    {
        await Start(more: Usd);
        var (random, ofTheTax, ofTheQuiet) = (new Random(seed), new Random(seed + 1), new Random(seed + 2));
        var products = new[]
        {
            Snzd, await Product(TiersInMoney(Before[Tiered])), await ProductWithTheDayCountOfTheTests(),
            await Product(TiersInMoney(Before[Quiet]), dormancyPeriod: DormancyPeriod.Of(DormancyDays)),
        };
        foreach (var product in new[] { Savings, Savings, Tiered, Tiered, OfTheTests, OfTheTests, Quiet, Quiet, Quiet })
        {
            // Half of the customers are persons, and half are organisations.
            var kind = _accounts.Count % 2 == 0 ? CustomerKind.Person : CustomerKind.Organisation;
            var customer = await CustomerWithNoTaxData(kind);
            _accounts.Add(new Held(await Database.OpenAccount(products[product], customer, Clock), product, customer, kind));
        }

        // Three of the customers have one account more, which earns nothing and is left alone. Two are in USD: a protection rule of another currency has something
        // to protect. One is in NZD, and takes its customer above the limit of the hosts' rule.
        var dollars = await Database.OpenProduct(Usd, clock: Clock);
        var cashInUsd = await Database.OpenGlAccount(GlAccountType.Asset, Usd, clock: Clock);
        await Credit(await Database.OpenAccount(dollars, _accounts[0].Customer, Clock), Money.Of(300m, Usd), cashInUsd);
        await Credit(await Database.OpenAccount(dollars, _accounts[1].Customer, Clock), Money.Of(750m, Usd), cashInUsd);
        await Credit(await Database.OpenAccount(await Database.OpenProduct(Nzd, clock: Clock), _accounts[2].Customer, Clock), 120_000m);

        for (var date = 1; date <= Dates + 1; date++)
        {
            if (date <= Dates)
            {
                await DoBusiness(random, _accounts.FindAll(account => account.Product != Quiet), random.Next(1, 6), date);
                await DoBusiness(ofTheQuiet, _accounts.FindAll(account => account.Product == Quiet), ofTheQuiet.Next(3) == 0 ? 1 : 0, date);
                await UseTheDormant(ofTheQuiet, date);
                await ChangeTaxData(ofTheTax, date);
            }

            if (date == Change - 3)
            {
                for (var product = 0; product < products.Length; product++)
                {
                    await ChangeRates(products[product], Day(Change), TiersInMoney(After[product]));
                }
            }

            foreach (var account in Day(date).ToDateOnly().Day == 1 ? _accounts : [])
            {
                account.IsPaid(date);
            }

            await CloseWithTheDayCountOfTheTests(date);

            Assert.That(await PastDays(), Is.EqualTo(_accounts.SelectMany(account => account.DaysAsTheBooksStand(date))), $"after the close of {Day(date)}");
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
    private async Task DoBusiness(Random random, List<Held> accounts, int postings, int date)
    {
        for (var left = postings; left > 0; left--)
        {
            var account = accounts[random.Next(accounts.Count)];
            var valueDate = Math.Max(1, date - random.Next(1, 41));
            var cents = random.NextInt64(1, account.Product == Tiered ? 3_000_000 : 400_000);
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
    private async Task DebitUnlessDormant(Held account, long cents, int date, int valueDate)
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

    /// <summary>Draws whether a customer gives other tax data on a business date, and sets it, from that date or from one of the two weeks after it.</summary>
    private async Task ChangeTaxData(Random random, int date)
    {
        if (random.Next(4) != 0)
        {
            return;
        }

        var account = _accounts[random.Next(_accounts.Count)];
        var from = date + random.Next(0, 15);
        long[] offered = account.Kind == CustomerKind.Person ? [1_050, 1_750, 3_000, 3_300, 3_900] : [2_800, 3_300, 3_900];
        var chosen = offered[random.Next(offered.Length)];

        // How each is taxed is written down here, and not asked of the tax rule.
        var (taxData, treatment, rate) = random.Next(5) switch
        {
            0 => (TaxData.Nothing, "noTaxNumber", (long?)4_500),
            1 => (Given("49091850", exempt: true), "exempt", null),
            2 => (Given("49091850"), "defaultRate", account.Kind == CustomerKind.Person ? 3_300 : 2_800),
            _ => (Given("49091850", chosen / 100m), "chosenRate", chosen),
        };
        Assert.That(
            await SetTaxData(account.Customer, Day(from), taxData), Is.EqualTo(new SetTaxDataOutcome.Set(TaxDataNumber.Of(account.TaxData.Count + 1))));
        account.TaxData.Add((from, treatment, rate));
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

    /// <summary>The accrual of each account for each date, with the adjusted days of that date added to it.</summary>
    private async Task<IReadOnlyList<(AccountNumber Account, int Day, string Interest)>> PastDays()
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var accruals = await context.Accruals.AsNoTracking().ToListAsync();
        var adjusted = (await context.InterestAdjustmentDays.AsNoTracking().ToListAsync()).ToLookup(row => (row.AccountId, row.AccrualDate), row => row.Amount);
        var all = new List<(AccountNumber Account, int Day, string Interest)>();
        foreach (var account in _accounts)
        {
            var id = (await IdOf(account.Number)).Value;
            all.AddRange(
                from row in accruals
                where row.AccountId == id
                orderby row.BusinessDate
                select (account.Number, row.BusinessDate.ToDateOnly().DayNumber - First.ToDateOnly().DayNumber + 1, adjusted[(id, row.BusinessDate)].Aggregate(row.Amount, (sum, its) => sum + its).ToString()));
        }

        return all;
    }

    private static Tiers TiersInMoney((long From, long Rate)[] tiers) => TiersOf([.. tiers.Select(tier => (tier.From / 100m, tier.Rate / 1000m))]);

    /// <summary>A posting that the test made, in cents, below zero for a debit. An interest payment has no id: the bank made it.</summary>
    private sealed record Made(PostingId? Id, int Booked, int Value, long Cents)
    {
        public bool Reverses { get; init; }

        public bool IsReversed { get; set; }
    }

    /// <summary>An account as the test keeps it: what was posted to it, and what it earned by that.</summary>
    private sealed class Held(AccountNumber number, int product, CustomerNumber customer, CustomerKind kind)
    {
        private long _paid;

        public AccountNumber Number => number;

        public int Product => product;

        public CustomerNumber Customer => customer;

        public CustomerKind Kind => kind;

        /// <summary>The tax data of its customer in the order of the numbers: from which day it holds, and how the customer is taxed by it, in hundredths of a percent.</summary>
        public List<(int From, string Treatment, long? Rate)> TaxData { get; } = [];

        /// <summary>The withholdings that it is to have had, each as the number of the tax data record, the treatment, the rate and the tax.</summary>
        public List<(int? TaxData, string Treatment, decimal? Rate, decimal Tax)> Withheld { get; } = [];

        public List<Made> Postings { get; } = [];

        public bool IsDormant { get; private set; }

        /// <summary>The day since which nobody has used it. The first is the day on which it was opened.</summary>
        public int UnusedSince { get; private set; } = 1;

        public int TimesMadeDormant { get; private set; }

        public int TimesOpenedAgain { get; private set; }

        /// <summary>How often it was not paid on a first of a month, because of what was booked back on it.</summary>
        public int TimesPassedOver { get; private set; }

        /// <summary>The interest payments that it is to have had, each as its date, the accrued interest and the money.</summary>
        public List<(BusinessDate Date, string Accrued, decimal Amount)> Paid { get; } = [];

        public long Balance => Postings.Sum(posting => posting.Cents);

        /// <summary>A posting that a customer asked for, on the day on which it was booked, whatever day it counts from.</summary>
        public void Uses(Made posting)
        {
            Postings.Add(posting);
            UnusedSince = posting.Booked;
        }

        /// <summary>Whether it is made dormant in the close of a day.</summary>
        public bool IsDue(int day) => product == Quiet && !IsDormant && day >= UnusedSince + DormancyDays;

        public void IsMadeDormant() => (IsDormant, TimesMadeDormant) = (true, TimesMadeDormant + 1);

        public void IsOpenedAgain(int day) => (IsDormant, UnusedSince, TimesOpenedAgain) = (false, day, TimesOpenedAgain + 1);

        /// <summary>
        /// What has accrued up to the close of a day since the last interest payment: the interest of every day by the books of that close, less all that was paid.
        /// The postings of later days are not in the books yet.
        /// </summary>
        public long Accrued(int close) => Enumerable.Range(1, close).Sum(day => InterestOf(day, close)) - _paid;

        public IEnumerable<(AccountNumber Account, int Day, string Interest)> DaysAsTheBooksStand(int close) =>
            Enumerable.Range(1, close).Select(day => (number, day, Text(InterestOf(day, close))));

        /// <summary>
        /// Pays on a first of a month what had accrued up to the close of the day before, when it comes to half a cent, and withholds the tax of it. Nothing is paid
        /// when the postings of the day have made the balance of a day before it lower than it was.
        /// </summary>
        public void IsPaid(int day)
        {
            if (Enumerable.Range(1, day - 1).Any(past => Postings.Where(posting => posting.Booked == day && posting.Value <= past).Sum(posting => posting.Cents) < 0))
            {
                TimesPassedOver++;
                return;
            }

            var accrued = Accrued(day - 1);
            if (accrued < HalfACent)
            {
                return;
            }

            Paid.Add((InterestFixture.Day(day), Text(accrued), Cents(accrued) / 100m));
            Postings.Add(new(null, day, day, Cents(accrued)));
            _paid += accrued;

            // The latest date that has come decides, and of two records from one date the one that was set last.
            var (record, treatment, rate) = ((int?)null, "noTaxNumber", (long?)4_500);
            var from = 0;
            for (var at = 0; at < TaxData.Count; at++)
            {
                if (TaxData[at].From <= day && TaxData[at].From >= from)
                {
                    (from, record, treatment, rate) = (TaxData[at].From, at + 1, TaxData[at].Treatment, TaxData[at].Rate);
                }
            }

            var tax = TaxOf(Cents(accrued), rate ?? 0);
            Withheld.Add((record, treatment, rate / 100m, tax / 100m));
            if (tax > 0)
            {
                Postings.Add(new(null, day, day, -tax));
            }
        }

        private long InterestOf(int day, int close)
        {
            var balance = Postings.Where(posting => posting.Value <= day && posting.Booked <= close).Sum(posting => posting.Cents);
            var (days, ofAYear) = product == OfTheTests ? (InterestFixture.Day(day).ToDateOnly().Day switch { 1 => 2, 2 => 0, _ => 1 }, 360) : (1, 365);
            return OfADay((day < Change ? Before : After)[product], balance, days, ofAYear);
        }
    }
}
