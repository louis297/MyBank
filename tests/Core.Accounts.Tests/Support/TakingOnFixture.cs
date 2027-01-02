using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// What the tests share that take accounts on (MG3 R14 to R19): a core whose first business date is 2026-12-06, the operation in a module transaction of the test,
/// and what it left. The products are plain ones: an account that brings interest is for the tests of Core.Interest, whose use case calls the operation.
/// </summary>
public abstract class TakingOnFixture : DormancyFixture
{
    /// <summary>The business date on which the tests take accounts on.</summary>
    protected static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);

    /// <summary>The day as at which they do.</summary>
    protected static readonly BusinessDate AsAt = BusinessDate.Of(2026, 12, 5);

    protected static readonly GlAccountNumber Transit = TakingOnFixtures.MigrationTransit(Nzd);

    /// <summary>The customer of the accounts, which was taken on itself.</summary>
    protected static readonly CustomerNumber TheCustomer = CustomerNumber.Of("C000005");

    /// <summary>The account number of whatever account a test does not say another of.</summary>
    protected static readonly AccountNumber TheNumber = AccountNumber.Of("99-0001-0000037-000");

    /// <summary>Makes the test's database, on 2026-12-06, with the migration transit account of each currency and the customer.</summary>
    protected async Task ReadyToTakeOn(params Currency[] others)
    {
        await InFastForwardFrom(TheDate, others);
        foreach (var currency in (Currency[])[Nzd, .. others])
        {
            await Database.OpenMigrationTransit(currency, Clock);
        }

        await Database.TakeOnCustomer(TheCustomer.Value, clock: Clock);
    }

    /// <summary>An account that brings this and nothing else.</summary>
    protected static AccountToTakeOn Brought(ProductCode product, decimal balance = 1250m, AccountNumber? number = null, Currency? currency = null) => new()
    {
        Number = number ?? TheNumber,
        Customer = TheCustomer,
        Product = product,
        FirstOpenedOn = BusinessDate.Of(2025, 3, 22),
        UnusedSince = BusinessDate.Of(2026, 11, 20),
        Balance = Money.Of(balance, currency ?? Nzd),
    };

    /// <summary>What the operation gave in a transaction of the test, as <c>load</c>.</summary>
    /// <param name="accounts">The accounts.</param>
    /// <param name="batch">The batch number.</param>
    /// <param name="transit">The migration transit accounts. None are those of the two currencies.</param>
    /// <param name="asAt">The day as at. None is the one of the tests.</param>
    /// <param name="time">The clock of the operation, when it is not that of the test.</param>
    /// <param name="taking">What takes the business date, when it does not by the clock of the test.</param>
    /// <param name="then">What the caller does with the outcome before its transaction commits.</param>
    protected async Task<AccountsTakingOnOutcome?> TakingOn(
        AccountToTakeOn[] accounts,
        int batch = 1,
        IReadOnlyDictionary<Currency, GlAccountNumber>? transit = null,
        BusinessDate? asAt = null,
        TimeProvider? time = null,
        BusinessDateTaking? taking = null,
        Action<AccountsTakingOnOutcome>? then = null)
    {
        var operation = new AccountsTakingOn(
            taking ?? Taking, new PostingEngine(taking ?? Taking, Clock), Postings, Chart, new ProductReading(ProductsStore.Contexts(Database.Core)), Rule, time ?? Clock);
        var run = await Transactions().RecordOnce(
            async (transaction, token) =>
            {
                var outcome = await operation.TakeOn(
                    transaction, BatchNumber.Of(batch), asAt ?? AsAt, transit ?? new Dictionary<Currency, GlAccountNumber> { [Nzd] = Transit, [Usd] = TakingOnFixtures.MigrationTransit(Usd) },
                    accounts, AskedBy.Of("load"), token);
                then?.Invoke(outcome);
                return outcome;
            },
            CancellationToken.None);
        return (run as UseCaseOutcome<AccountsTakingOnOutcome>.Done)?.Value;
    }

    /// <summary>The answers of the operation, one for each account.</summary>
    protected async Task<AccountTakingOnAnswer[]> TakeOn(
        AccountToTakeOn[] accounts, int batch = 1, IReadOnlyDictionary<Currency, GlAccountNumber>? transit = null, TimeProvider? time = null) =>
        await TakingOn(accounts, batch, transit, time: time) is AccountsTakingOnOutcome.Answered answered ? [.. answered.Answers] : [];

    /// <summary>Takes one account on, and gives its account id.</summary>
    protected async Task<AccountId> TakenOn(AccountToTakeOn account)
    {
        var answer = (await TakeOn([account])).SingleOrDefault();
        Assert.That(answer, Is.InstanceOf<AccountTakingOnAnswer.TakenOn>());
        return ((AccountTakingOnAnswer.TakenOn)answer!).Id;
    }

    protected static AccountTakingOnAnswer Refused(AccountTakingOnRefusal reason) => new AccountTakingOnAnswer.Refused(reason);

    /// <summary>The opening posting of an account, or null.</summary>
    protected Task<Posting?> OpeningPosting(AccountId account, int batch = 1) =>
        Postings.Read(OpeningReferences.OfAnAccount(BatchNumber.Of(batch), account), CancellationToken.None);

    /// <summary>The row of an account, or null when no account has the number.</summary>
    protected async Task<AccountRecord?> Row(AccountNumber number)
    {
        await using var context = Context();
        return await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.AccountNumber == number.Value);
    }

    /// <summary>The take-on record of an account, or null.</summary>
    protected async Task<AccountTakenOnRecord?> TakeOnRecord(AccountId account)
    {
        await using var context = Context();
        return await context.AccountsTakenOn.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == account.Value);
    }

    /// <summary>How many accounts, balance rows, take-on records and postings there are.</summary>
    protected async Task<(int Accounts, int Balances, int TakenOn, int Postings)> Counts()
    {
        await using var context = Context();
        return (await context.Accounts.CountAsync(), await context.AccountBalances.CountAsync(), await context.AccountsTakenOn.CountAsync(), await CountOfPostings());
    }
}
