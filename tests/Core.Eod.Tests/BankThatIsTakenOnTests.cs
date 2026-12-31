using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>MG3 R35: a bank that is taken on whole holds what it brought, and goes on like any other.</summary>
public sealed class BankThatIsTakenOnTests : EodFixture
{
    private const int Seed = 20261206;

    private static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate Payday = BusinessDate.Of(2027, 1, 1);
    private static readonly AskedBy Local = AskedBy.Of("local");

    [Test]
    public async Task It_holds_what_it_brought_and_goes_on_over_its_first_interest_payment()
    {
        await InFastForwardFrom(TheDate, "NZD", "USD");
        var bank = await SmallBank.Prepare(Database, Clock);
        await bank.TakeOn(Database, Clock);
        await HoldsWhatItBrought(bank);

        await Close(bank, TheDate);
        await EachAccrualIsOfTheBalanceThatWasBrought(bank);
        await OnlyTheOneThatWasDueIsDormant(bank);

        // From here on the interest of the first customer is taxed.
        await SetTaxData(bank.Customers[0].Number, new TaxData(new NewZealandTaxRule().Read("49091850"), null, false));
        var random = new Random(Seed);
        for (var date = TheDate.AddDays(1); date <= Payday.AddDays(1); date = date.AddDays(1))
        {
            await DoBusiness(bank, date, random);
            await Close(bank, date);
            if (date == Payday)
            {
                await EachAccountIsPaidWhatItBroughtAndHasAccrued(bank);
            }
        }

        Assert.That(await Stands(), Is.EqualTo((Payday.AddDays(2), Ledger.Domain.BusinessDateState.Open)));
    }

    [Test]
    public async Task Two_callers_at_once_that_take_it_on_in_pages_of_three_make_the_same_books()
    {
        await InFastForwardFrom(TheDate, "NZD", "USD");
        var bank = await SmallBank.Prepare(Database, Clock);

        await Task.WhenAll(Task.Run(() => bank.TakeOn(Database, Clock, inPagesOf: 3)), Task.Run(() => bank.TakeOn(Database, Clock, inPagesOf: 3)));

        await HoldsWhatItBrought(bank);
        await Close(bank, TheDate);
        await EachAccrualIsOfTheBalanceThatWasBrought(bank);
        await OnlyTheOneThatWasDueIsDormant(bank);
    }

    /// <summary>The core says of the bank what its figures say, and every check and every comparison holds.</summary>
    private async Task HoldsWhatItBrought(SmallBank bank)
    {
        var trialBalance = await new TrialBalanceReading(Transactions()).AsTheBooksStand(CancellationToken.None);
        Assert.That(trialBalance.IsBalanced, Is.True);
        foreach (var currency in SmallBank.Currencies)
        {
            var rows = trialBalance.Currencies.Single(its => its.Currency == currency).Rows;
            Assert.That(rows.ToDictionary(row => row.Number.Value, row => row.Balance.Amount), Is.EqualTo(Expected(bank, currency)));
        }

        foreach (var brought in bank.Accounts)
        {
            await HoldsWhatItBrought(brought);
        }

        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            Assert.That((await context.CustomersTakenOn.CountAsync(), await context.AccountsTakenOn.CountAsync()), Is.EqualTo((bank.Customers.Count, bank.Accounts.Count)));
        }

        Assert.That((await Comparing.Compare(CancellationToken.None)).Agrees, Is.True, "the subledger and the GL");
        Assert.That((await ComparingInterest.Compare(CancellationToken.None)).Agrees, Is.True, "the interest");
        var proof = await Proving().Prove(AccountsFixtures.RequestId(), Local, CancellationToken.None);
        Assert.That((proof as ProveBooksOutcome.Recorded)?.Run.Found.Books, Is.EqualTo(ProvedBooks.Agree));
        await EveryCheckHolds();
    }

    /// <summary>
    /// The balance of each GL account of a currency: what it brought, what the accounts brought, and their opening accrued interest on the interest expense and the
    /// interest payable. The migration transit account holds zero.
    /// </summary>
    private static Dictionary<string, decimal> Expected(SmallBank bank, Currency currency)
    {
        var accounts = bank.Accounts.Where(its => its.Account.Balance.Currency == currency).ToList();
        var interest = accounts.Sum(its => InCents(its.OpeningAccruedInterest.Amount));
        decimal Brought(string number) => bank.GlBalances.Where(its => its.GlAccount == SmallBank.GlAccount(number, currency)).Sum(its => its.Balance.Amount);
        return new Dictionary<string, decimal>
        {
            [$"1010-{currency.Code}"] = Brought("1010"),
            [$"1090-{currency.Code}"] = 0m,
            [$"2010-{currency.Code}"] = accounts.Sum(its => its.Account.Balance.Amount),
            [$"2020-{currency.Code}"] = interest,
            [$"2030-{currency.Code}"] = Brought("2030"),
            [$"2040-{currency.Code}"] = Brought("2040"),
            [$"5010-{currency.Code}"] = Brought("5010") + interest,
        };
    }

    private async Task HoldsWhatItBrought(AccountWithInterest brought)
    {
        var (asked, called) = (brought.Account, brought.Account.Number.Value);
        var account = (await Read(asked.Number))!;
        Assert.That(
            (account.Customer, account.Product, account.OpenedOn, account.Balance.State),
            Is.EqualTo((asked.Customer, asked.Product, TheDate, AccountState.Open)), called);
        Assert.That(
            (account.Balance.Kept, account.Balance.Available, account.Balance.UnusedSince),
            Is.EqualTo((asked.Balance, asked.Balance - asked.OnHold, asked.UnusedSince)), called);
        Assert.That((await HoldsOf(asked.Number)).Select(hold => new HoldToTakeOn(hold.Money, hold.Reason)), Is.EqualTo(asked.Holds), called);
        Assert.That(account.Freeze is { } freeze ? new AccountFreezeToTakeOn(freeze.Blocks, freeze.Reason) : null, Is.EqualTo(asked.Freeze), called);
        Assert.That(
            account.TakenOn, Is.EqualTo(new AccountTakeOn(TakingOnFixtures.Batch, TheDate.AddDays(-1), asked.FirstOpenedOn, asked.UnusedSince)), called);
        var interest = (await new InterestReading(InterestStore.Contexts(Database.Core), AccountsRead).Read(asked.Number, CancellationToken.None))!;
        Assert.That(interest.Accrued, Is.EqualTo(brought.OpeningAccruedInterest), called);
        Assert.That(interest.Opening?.Accrued, Is.EqualTo(PaysInterest(brought) ? brought.OpeningAccruedInterest : null), called);
    }

    /// <summary>Closes the business date by a run with the step list of the hosts. After it every check of the books holds.</summary>
    private async Task Close(SmallBank bank, BusinessDate date)
    {
        Assert.That(await Run(date, OfTheHosts()), Is.EqualTo(Closed(date.AddDays(1))), $"{date}, of {bank.Accounts.Count} accounts and the seed {Seed}");
        await EveryCheckHolds();
        Assert.That((await ComparingInterest.Compare(CancellationToken.None)).Agrees, Is.True, $"the interest after {date}");
    }

    private async Task EveryCheckHolds()
    {
        Assert.That(await LedgerBooks.Problems(Database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(Database), Is.Empty);
        Assert.That(await ProductBooks.Problems(Database), Is.Empty);
        Assert.That(await InterestBooks.Problems(Database), Is.Empty);
        Assert.That(await EodRuns.Problems(Database), Is.Empty);
        Assert.That(await BusinessDateHistory.Problems(Database), Is.Empty);
    }

    /// <summary>One rate holds for every balance: 3.65 in NZD, which is a ten-thousandth of the balance a day, and 1.825 in USD, which is half of that.</summary>
    private async Task EachAccrualIsOfTheBalanceThatWasBrought(SmallBank bank)
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var rows = await context.Accruals.AsNoTracking().ToListAsync();
        var expected = new List<(long, BusinessDate, Money, string)>();
        foreach (var brought in bank.Accounts.Where(PaysInterest))
        {
            var balance = brought.Account.Balance;
            var amount = balance.Amount / (balance.Currency == Nzd ? 10_000m : 20_000m);
            expected.Add(((await Read(brought.Account.Number))!.Id.Value, TheDate, balance, UnroundedAmount.FromCalculation(amount, balance.Currency).ToString()));
        }

        Assert.That(rows.Select(row => (row.AccountId, row.BusinessDate, row.Balance, row.Amount.ToString())), Is.EquivalentTo(expected));
    }

    private async Task OnlyTheOneThatWasDueIsDormant(SmallBank bank)
    {
        foreach (var number in bank.Accounts.Select(its => its.Account.Number))
        {
            Assert.That((await Read(number))!.Balance.State, Is.EqualTo(number == bank.Dormant ? AccountState.Dormant : AccountState.Open), number.Value);
        }
    }

    /// <summary>
    /// The interest payment of each account is of what it brought and of its accruals and interest adjustments to the end of December, as one amount, rounded once. What
    /// it has accrued then counts from zero.
    /// </summary>
    private async Task EachAccountIsPaidWhatItBroughtAndHasAccrued(SmallBank bank)
    {
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var paid = 0;
        foreach (var brought in bank.Accounts)
        {
            var (id, called) = ((await Read(brought.Account.Number))!.Id.Value, brought.Account.Number.Value);
            var earned = (await context.Accruals.AsNoTracking().Where(row => row.AccountId == id).ToListAsync()).Select(row => (row.BusinessDate, row.Amount.Amount))
                .Concat((await context.InterestAdjustments.AsNoTracking().Where(row => row.AccountId == id).ToListAsync()).Select(row => (row.BusinessDate, row.Amount.Amount)))
                .ToLookup(its => its.BusinessDate < Payday, its => its.Amount);
            var due = brought.OpeningAccruedInterest.Amount + earned[true].Sum();

            var payments = await context.InterestPayments.AsNoTracking().Where(row => row.AccountId == id).ToListAsync();

            Assert.That(
                payments.Select(row => (row.BusinessDate, row.AccruedInterest.Amount, row.Amount.Amount)),
                Is.EqualTo(InCents(due) > 0m ? new[] { (Payday, due, InCents(due)) } : []), called);
            var withholdings = await context.Withholdings.AsNoTracking().Where(row => row.AccountId == id).ToListAsync();
            Assert.That(withholdings.Select(row => row.InterestPaymentId), Is.EqualTo(payments.Select(row => row.InterestPaymentId)), called);
            Assert.That(withholdings.Select(row => row.Amount.Amount > 0m), Is.EqualTo(payments.Select(_ => brought.Account.Customer == bank.Customers[0].Number)), called);
            var row = await context.AccruedInterest.AsNoTracking().SingleOrDefaultAsync(its => its.AccountId == id);
            Assert.That(row?.Amount.Amount, Is.EqualTo(PaysInterest(brought) ? (payments.Count > 0 ? 0m : due) + earned[false].Sum() : null), called);
            paid += payments.Count;
        }

        Assert.That(paid, Is.EqualTo(7), "every account under a product that pays interest but the one that never held anything");
    }

    /// <summary>
    /// The business of a date: a few credits and debits, drawn from the seed, on accounts that nothing blocks; and on one date each a release of a hold that was brought,
    /// a lifting of a freeze that was, and a credit that counts from the opening date.
    /// </summary>
    private async Task DoBusiness(SmallBank bank, BusinessDate date, Random random)
    {
        var (withHolds, frozen) = (bank.Accounts[2].Account.Number, bank.Accounts[3].Account.Number);
        if (date == TheDate.AddDays(4))
        {
            var hold = (await HoldsOf(withHolds))[0].Id;
            Assert.That(
                await new HoldReleasing(Transactions(), Taking, Clock, NullLogger<HoldReleasing>.Instance).Release(hold, StatedReason.Of("The card payment came"), Local, CancellationToken.None),
                Is.InstanceOf<ReleaseHoldOutcome.Released>());
        }

        if (date == TheDate.AddDays(8))
        {
            var freeze = (await Read(frozen))!.Freeze!.Id;
            Assert.That(
                await new AccountFreezeLifting(Transactions(), Taking, Clock, NullLogger<AccountFreezeLifting>.Instance).Lift(freeze, StatedReason.Of("The order ended"), Local, CancellationToken.None),
                Is.InstanceOf<LiftAccountFreezeOutcome.Lifted>());
            await Book(credit: false, bank.Accounts[3], 1_000m);
        }

        if (date == TheDate.AddDays(14))
        {
            await Book(credit: true, bank.Accounts[0], 500m, valueDate: TheDate);
        }

        int[] free = [0, 2, 7, 8, 9];
        for (var at = random.Next(0, 4); at > 0; at--)
        {
            await Book(credit: random.Next(2) == 0, bank.Accounts[free[random.Next(free.Length)]], random.Next(1, 3_000) / 100m);
        }
    }

    private async Task Book(bool credit, AccountWithInterest its, decimal amount, BusinessDate? valueDate = null)
    {
        var currency = its.Account.Balance.Currency;
        var (reference, money, settlement) = (LedgerFixtures.PostingReference(), Money.Of(amount, currency), SmallBank.GlAccount("1010", currency));
        var postings = new AccountPostings(Transactions(), Taking, Engine(), Postings, NullLogger<AccountPostings>.Instance);
        var outcome = credit
            ? await postings.Credit(reference, its.Account.Number, money, settlement, valueDate, null, Local, CancellationToken.None)
            : await postings.Debit(reference, its.Account.Number, money, settlement, valueDate, null, Local, CancellationToken.None);
        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>(), $"{its.Account.Number}, {amount}, the seed {Seed}");
    }

    private async Task SetTaxData(CustomerNumber customer, TaxData taxData) => Assert.That(
        await new TaxDataSetting(Transactions(), Taking, new CustomersReading(AccountsStore.Contexts(Database.Core)), new NewZealandTaxRule(), Clock, NullLogger<TaxDataSetting>.Instance).Set(
            TaxDataRequestId.Of(AccountsFixtures.RequestId().Value), new TaxDataChange(customer, TheDate.AddDays(1), taxData), Local, CancellationToken.None),
        Is.InstanceOf<SetTaxDataOutcome.Set>());

    private static bool PaysInterest(AccountWithInterest its) => its.Account.Product.Value.StartsWith('S');

    private static decimal InCents(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private AccountReading AccountsRead => new(AccountsStore.Contexts(Database.Core));

    private Task<Account?> Read(AccountNumber number) => AccountsRead.Read(number, CancellationToken.None);

    private async Task<IReadOnlyList<HoldInPlace>> HoldsOf(AccountNumber number) => (await new AccountHoldsReading(Transactions()).Read(number, CancellationToken.None))!.Holds;

    private SubledgerComparing Comparing => new(Transactions(), new TrialBalanceReading(Transactions()), new AccountTotalsReading());

    private InterestComparing ComparingInterest =>
        new(Transactions(), new ProductReading(ProductsStore.Contexts(Database.Core)), new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)), Balances);
}
