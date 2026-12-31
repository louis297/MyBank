using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Testing;

/// <summary>
/// The small bank (MG3 R33): a bank that was kept elsewhere, in NZD and in USD, with six customers and ten accounts, and what it brings at the close of the day before
/// the business date of the test. Its figures are here, by hand, and a test holds the core to them.
/// </summary>
public sealed class SmallBank
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly DormancyPeriod AYear = DormancyPeriod.Of(365);

    private SmallBank(IReadOnlyList<CustomerToTakeOn> customers, IReadOnlyList<AccountWithInterest> accounts, IReadOnlyList<(GlAccountNumber GlAccount, Money Balance)> glBalances) =>
        (Customers, Accounts, GlBalances) = (customers, accounts, glBalances);

    /// <summary>The two currencies, in which the test's database keeps its books.</summary>
    public static IReadOnlyList<Currency> Currencies { get; } = [Nzd, Usd];

    /// <summary>The six customers, four persons and two organisations.</summary>
    public IReadOnlyList<CustomerToTakeOn> Customers { get; }

    /// <summary>
    /// The ten accounts. In their order: a plain one; one that brings nothing; one with two holds; one for each kind of account freeze; one with a hold and a freeze;
    /// one whose day lies a dormancy period back; one that had earned nothing; one whose interest rounds down; and a plain one in USD.
    /// </summary>
    public IReadOnlyList<AccountWithInterest> Accounts { get; }

    /// <summary>The account whose day lies a dormancy period back when the business date closes on which the bank is taken on.</summary>
    public AccountNumber Dormant => Accounts[6].Account.Number;

    /// <summary>What the GL accounts bring beside the accounts. With them each migration transit account holds zero.</summary>
    public IReadOnlyList<(GlAccountNumber GlAccount, Money Balance)> GlBalances { get; }

    /// <summary>The GL account of the chart of a core that is loaded with this number and in this currency (MG3 R36).</summary>
    public static GlAccountNumber GlAccount(string number, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return GlAccountNumber.Of($"{number}-{currency.Code}");
    }

    /// <summary>
    /// Opens the chart of a core that is loaded, and in each currency a product that pays interest and sets a dormancy period and one that does neither. Gives what the
    /// bank brings. Nothing of it is taken on yet.
    /// </summary>
    /// <param name="database">The test database, which takes business and keeps its books in NZD and in USD.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    public static async Task<SmallBank> Prepare(TestDatabase database, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        foreach (var (currency, rate) in new[] { (Nzd, 3.65m), (Usd, 1.825m) })
        {
            Task<GlAccountNumber> Open(string number, GlAccountType type, bool hasSubledger = false) =>
                database.OpenGlAccount(type, currency, hasSubledger, clock, GlAccount(number, currency));
            await Open("1010", GlAccountType.Asset);
            await Open("2040", GlAccountType.Liability);
            await database.OpenMigrationTransit(currency, clock);
            var deposits = await Open("2010", GlAccountType.Liability, hasSubledger: true);
            await database.OpenProduct(
                currency,
                deposits,
                DayCountWord.Of("actual365"),
                Tiers.Of(Tier.Of(Money.Zero(currency), AnnualRate.Of(rate))),
                clock,
                new InterestGlAccounts(await Open("5010", GlAccountType.Expense), await Open("2020", GlAccountType.Liability)),
                await Open("2030", GlAccountType.Liability),
                AYear,
                Savings(currency));
            await database.OpenProduct(currency, deposits, clock: clock, @as: Everyday(currency));
        }

        return AsAt((await TakingOnFixtures.Today(database, clock ?? TimeProvider.System)).AddDays(-1));
    }

    /// <summary>
    /// Takes the whole bank on: its customers, then its accounts, then the balances of its GL accounts. What another caller has taken on already is let be. Throws for
    /// anything that is refused.
    /// </summary>
    /// <param name="database">The test database, which <see cref="Prepare"/> was given.</param>
    /// <param name="clock">The system time. None is the real one.</param>
    /// <param name="inPagesOf">How many customers or accounts a page has at most.</param>
    public async Task TakeOn(TestDatabase database, TimeProvider? clock = null, int inPagesOf = TakingOnAccounts.LongestPage)
    {
        foreach (var page in Customers.Chunk(inPagesOf))
        {
            var outcome = await database.TakeOnCustomers(page, clock);
            Hold(outcome is TakeCustomersOnOutcome.Answered { Answers: var answers } && answers.All(answer => answer is not CustomerTakingOnAnswer.Refused), outcome);
        }

        foreach (var page in Accounts.Chunk(inPagesOf))
        {
            var outcome = await database.TakeOnAccounts(page, clock);
            Hold(outcome is TakeAccountsOnOutcome.Answered { Answers: var answers } && answers.All(answer => answer is not TakeAccountOnAnswer.Refused), outcome);
        }

        foreach (var (glAccount, balance) in GlBalances)
        {
            var outcome = await database.BringBalance(glAccount, balance, clock);
            Hold(outcome is GlOpeningPostingOutcome.Posted or GlOpeningPostingOutcome.AlreadyPosted, outcome);
        }
    }

    private static void Hold(bool taken, object outcome)
    {
        if (!taken)
        {
            throw new InvalidOperationException($"The small bank was not taken on: {outcome}.");
        }
    }

    private static ProductCode Savings(Currency currency) => ProductCode.Of($"S{currency.Code}");

    private static ProductCode Everyday(Currency currency) => ProductCode.Of($"E{currency.Code}");

    private static SmallBank AsAt(BusinessDate asAt)
    {
        var accounts = new List<AccountWithInterest>();
        void Account(int customer, ProductCode product, Money balance, decimal interest, int unusedFor, decimal[]? holds = null, FreezeBlocks? freeze = null) =>
            accounts.Add(new AccountWithInterest(
                new AccountToTakeOn
                {
                    Number = TakingOnFixtures.NumberKeptElsewhere(accounts.Count + 1),
                    Customer = Number(customer),
                    Product = product,
                    FirstOpenedOn = asAt.AddDays(-700 - accounts.Count),
                    UnusedSince = asAt.AddDays(-unusedFor),
                    Balance = balance,
                    Holds = [.. (holds ?? []).Select((amount, at) => new HoldToTakeOn(Money.Of(amount, balance.Currency), StatedReason.Of($"Hold {at + 1} of the small bank")))],
                    Freeze = freeze is { } blocks ? new AccountFreezeToTakeOn(blocks, StatedReason.Of("Freeze of the small bank")) : null,
                },
                UnroundedAmount.FromCalculation(interest, balance.Currency)));

        Money InNzd(decimal amount) => Money.Of(amount, Nzd);
        Money InUsd(decimal amount) => Money.Of(amount, Usd);
        Account(1, Savings(Nzd), InNzd(10_250.40m), 13.16m, unusedFor: 3);
        Account(1, Savings(Nzd), InNzd(0m), 0m, unusedFor: 40);
        Account(2, Savings(Nzd), InNzd(2_000m), 0.8767m, unusedFor: 0, holds: [100m, 25.50m]);
        Account(2, Savings(Nzd), InNzd(5_000m), 2.5m, unusedFor: 120, freeze: FreezeBlocks.Debits);
        Account(3, Everyday(Nzd), InNzd(750.25m), 0m, unusedFor: 330, freeze: FreezeBlocks.AllActivity);
        Account(4, Savings(Usd), InUsd(1_200m), 1.005m, unusedFor: 7, holds: [300m], freeze: FreezeBlocks.Debits);
        Account(4, Savings(Nzd), InNzd(321.09m), 0.1605m, unusedFor: 364);
        Account(5, Savings(Usd), InUsd(4_000m), 0m, unusedFor: 1);
        Account(5, Savings(Usd), InUsd(6_543.21m), 7.1249m, unusedFor: 12);
        Account(6, Everyday(Usd), InUsd(900m), 0m, unusedFor: 60);

        CustomerToTakeOn Customer(int place) => new(
            Number(place),
            new CustomerContent(place is 3 or 6 ? CustomerKind.Organisation : CustomerKind.Person, CustomerName.Of($"Customer {place} of the small bank")));

        // The accounts hold 18,321.74 in NZD and 12,643.21 in USD. An asset and an expense are the other side of them and of the other liabilities.
        return new SmallBank([.. Enumerable.Range(1, 6).Select(Customer)], accounts,
        [
            (GlAccount("1010", Nzd), InNzd(18_279.99m)),
            (GlAccount("2030", Nzd), InNzd(43.13m)),
            (GlAccount("2040", Nzd), InNzd(15.12m)),
            (GlAccount("5010", Nzd), InNzd(100m)),
            (GlAccount("1010", Usd), InUsd(12_600m)),
            (GlAccount("2030", Usd), InUsd(6.79m)),
            (GlAccount("5010", Usd), InUsd(50m)),
        ]);
    }

    private static CustomerNumber Number(int place) => CustomerNumber.Of($"C{place:D6}");
}
