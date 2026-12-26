using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>What the tests share that make accounts dormant (PE5 R9 to R12): the operation, and closes with a step list whose only step calls it.</summary>
public abstract class DormancyFixture : RestraintFixture
{
    protected MadeDormantMeter Meter { get; } = new();

    protected ListLogger<MakingDormant> DormancyLog { get; } = new();

    [TearDown]
    public void NothingListens() => Meter.Dispose();

    /// <summary>The operation, with pages of so many accounts.</summary>
    protected MakingDormant Making(int page = MakingDormant.UsualSize, TimeSpan? lockTimeout = null, TimeProvider? time = null, ILogger<MakingDormant>? log = null)
    {
        var contexts = AccountsStore.Contexts(Database.Core);
        return new MakingDormant(
            Transactions(lockTimeout), contexts, new ProductReading(ProductsStore.Contexts(Database.Core)), new AccountsWithProductsReading(contexts), time ?? Clock, Meter.Factory,
            log ?? DormancyLog)
        {
            AccountsInAPage = page,
        };
    }

    /// <summary>Makes dormant the accounts that are due on a date, in pages of so many accounts.</summary>
    protected Task<MakeDormantOutcome> MakeDormant(BusinessDate date, int page = MakingDormant.UsualSize) =>
        Making(page).MakeDormant(date, CancellationToken.None, CancellationToken.None);

    /// <summary>Closes every business date up to this one, each by a run with the dormancy step alone.</summary>
    protected Task CloseUpTo(BusinessDate date) => RunUpTo(date, new Step(Making()));

    protected async Task StartTheClose(BusinessDate date) => Assert.That(await Closing().Start(date, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

    protected async Task EndTheClose(BusinessDate date) => Assert.That(await Closing().Finish(date, CancellationToken.None), Is.InstanceOf<FinishCloseOutcome.Closed>());

    /// <summary>The state of each of the accounts.</summary>
    protected async Task<IReadOnlyList<AccountState?>> StatesOf(IEnumerable<AccountNumber> accounts)
    {
        var states = new List<AccountState?>();
        foreach (var account in accounts)
        {
            states.Add(await StateOf(account));
        }

        return states;
    }

    /// <summary>Each change of state of an account, as one line of text.</summary>
    protected async Task<IReadOnlyList<string>> ChangesOf(AccountNumber account) =>
        [.. (await Changes(account)).Select(row => $"{row.ChangedOn} {row.FromState} {row.ToState} {row.ChangedBy}")];

    /// <summary>How many postings the ledger has.</summary>
    protected async Task<int> CountOfPostings()
    {
        await using var context = LedgerStore.Contexts(Database.Core).Create();
        return await context.Postings.CountAsync();
    }

    private sealed class Step(MakingDormant making) : IEodStep
    {
        public StepName Name { get; } = StepName.Of("makeDormant");

        public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
            await making.MakeDormant(date, stopAsked, cancellationToken) is MakeDormantOutcome.MadeDormant made
                ? new StepOutcome.Ended(StepCount.Of(made.Count))
                : new StepOutcome.TryAgainLater();
    }
}
