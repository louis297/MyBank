using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE6 R16 and R32: two months of business from a seed, with postings into the past. After every close the accrual and the adjusted days of each past day add up to
/// the day's interest by the books as they stand, by a calculation that shares nothing with the code of the bank.
/// </summary>
public sealed class TwoMonthsTests : InterestFixture
{
    /// <summary>The business dates of November and December. The one after them, 2027-01-01, pays the interest of December.</summary>
    private const int Dates = 61;

    /// <summary>The day from which other rates hold: 2026-12-10.</summary>
    private const int Change = 40;

    /// <summary>The rates of the three products before and after the change: from how many cents each holds, and thousandths of a percent.</summary>
    private static readonly (long From, long Rate)[][] Before = [[(0, 3_650)], [(0, 1_825), (1_000_000, 3_650), (5_000_000, 5_475)], [(0, 3_650)]];
    private static readonly (long From, long Rate)[][] After = [[(0, 2_920)], [(0, 1_460), (1_000_000, 4_015), (5_000_000, 5_110)], [(0, 4_745)]];

    /// <summary>The places of the products in the two lists.</summary>
    private const int Savings = 0;
    private const int Tiered = 1;
    private const int OfTheTests = 2;

    private readonly List<Held> _accounts = [];

    [TestCase(20261101)]
    public async Task After_every_close_the_interest_of_each_past_day_is_by_the_books_as_they_stand(int seed)
    {
        await Start();
        var random = new Random(seed);
        var products = new[] { Snzd, await Product(TiersInMoney(Before[Tiered])), await ProductWithTheDayCountOfTheTests() };
        foreach (var product in new[] { Savings, Savings, Tiered, Tiered, OfTheTests, OfTheTests })
        {
            _accounts.Add(new Held(await AccountThatHolds(0m, products[product]), product));
        }

        for (var date = 1; date <= Dates + 1; date++)
        {
            if (date <= Dates)
            {
                await DoBusiness(random, date);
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
        }

        foreach (var account in _accounts)
        {
            Assert.That(await PaidTo(account.Number), Is.EqualTo(account.Paid));
            Assert.That((await Kept(account.Number), await AccruedOf(account.Number)), Is.EqualTo((account.Balance / 100m, Text(account.Accrued(Dates + 1)))));
        }

        Assert.That((await Compare()).Agrees, Is.True);

        // What the seed drew has what the rules are about.
        Assert.That(_accounts.Sum(account => account.Paid.Count), Is.GreaterThanOrEqualTo(8));
        Assert.That(_accounts.SelectMany(account => account.Postings).Count(posting => posting.Reverses), Is.GreaterThanOrEqualTo(10));
        Assert.That(_accounts.SelectMany(account => account.Postings).Count(posting => posting.Value < posting.Booked && posting.Cents < 0), Is.GreaterThanOrEqualTo(10));
    }

    /// <summary>Draws the postings of a business date and makes them.</summary>
    private async Task DoBusiness(Random random, int date)
    {
        for (var left = random.Next(1, 6); left > 0; left--)
        {
            var account = _accounts[random.Next(_accounts.Count)];
            var valueDate = Math.Max(1, date - random.Next(1, 41));
            var cents = random.NextInt64(1, account.Product == Tiered ? 3_000_000 : 400_000);
            switch (random.Next(10))
            {
                case 0 or 1 or 2:
                    account.Postings.Add(new(await Credit(account.Number, cents / 100m), date, date, cents));
                    break;
                case 3 or 4 or 5 when valueDate < date:
                    account.Postings.Add(new(await Credit(account.Number, cents / 100m, Day(valueDate)), date, valueDate, cents));
                    break;
                case 6 when account.Balance > 1:
                    cents = random.NextInt64(1, account.Balance);
                    account.Postings.Add(new(await Debit(account.Number, cents / 100m), date, date, -cents));
                    break;
                case 7 when account.Balance > 1 && valueDate < date:
                    cents = random.NextInt64(1, account.Balance);
                    account.Postings.Add(new(await Debit(account.Number, cents / 100m, Day(valueDate)), date, valueDate, -cents));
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

    private static Core.Products.Domain.Tiers TiersInMoney((long From, long Rate)[] tiers) => TiersOf([.. tiers.Select(tier => (tier.From / 100m, tier.Rate / 1000m))]);

    /// <summary>A posting that the test made, in cents, below zero for a debit. An interest payment has no id: the bank made it.</summary>
    private sealed record Made(PostingId? Id, int Booked, int Value, long Cents)
    {
        public bool Reverses { get; init; }

        public bool IsReversed { get; set; }
    }

    /// <summary>An account as the test keeps it: what was posted to it, and what it earned by that.</summary>
    private sealed class Held(AccountNumber number, int product)
    {
        private long _paid;

        public AccountNumber Number => number;

        public int Product => product;

        public List<Made> Postings { get; } = [];

        /// <summary>The interest payments that it is to have had, each as its date, the accrued interest and the money.</summary>
        public List<(Primitives.BusinessDate Date, string Accrued, decimal Amount)> Paid { get; } = [];

        public long Balance => Postings.Sum(posting => posting.Cents);

        /// <summary>
        /// What has accrued up to the close of a day since the last interest payment: the interest of every day by the books of that close, less all that was paid.
        /// The postings of later days are not in the books yet.
        /// </summary>
        public long Accrued(int close) => Enumerable.Range(1, close).Sum(day => InterestOf(day, close)) - _paid;

        public IEnumerable<(AccountNumber Account, int Day, string Interest)> DaysAsTheBooksStand(int close) =>
            Enumerable.Range(1, close).Select(day => (number, day, Text(InterestOf(day, close))));

        /// <summary>Pays on a first of a month what had accrued up to the close of the day before, when it comes to half a cent.</summary>
        public void IsPaid(int day)
        {
            var accrued = Accrued(day - 1);
            if (accrued < HalfACent)
            {
                return;
            }

            Paid.Add((InterestFixture.Day(day), Text(accrued), Cents(accrued) / 100m));
            Postings.Add(new(null, day, day, Cents(accrued)));
            _paid += accrued;
        }

        private long InterestOf(int day, int close)
        {
            var balance = Postings.Where(posting => posting.Value <= day && posting.Booked <= close).Sum(posting => posting.Cents);
            var (days, ofAYear) = product == OfTheTests ? (InterestFixture.Day(day).ToDateOnly().Day switch { 1 => 2, 2 => 0, _ => 1 }, 360) : (1, 365);
            return OfADay((day < Change ? Before : After)[product], balance, days, ofAYear);
        }
    }
}
