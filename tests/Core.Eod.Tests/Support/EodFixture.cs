using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests.Support;

/// <summary>
/// What the tests of Core.Eod share, beside what the tests of the ledger do: a run and a tick of EOD over the test's database, with the steps that
/// the test names, the rows of the record, and what EOD logs and counts.
/// </summary>
public abstract class EodFixture : PostingFixture
{
    [TearDown]
    public void LetTheMeterGo() => Meter.Dispose();

    /// <summary>What the check of the runs finds after a test that finishes a date past its run. The code of a host finishes none so.</summary>
    protected IReadOnlyList<string> WrongWithTheRuns { get; set; } = [];

    /// <summary>After each test the runs are whole (PE3 R30), beside what the tests of the ledger check. It is run before the database goes.</summary>
    [TearDown]
    public async Task TheRunsAreWhole()
    {
        if (HasADatabase && !WroteWrongRows)
        {
            Assert.That(await EodRuns.Problems(Database), Is.EqualTo(WrongWithTheRuns));
            Assert.That(await InterestBooks.Problems(Database), Is.Empty);
        }
    }

    protected EodMeter Meter { get; } = new();

    protected ListLogger<EodTick> EodLog { get; } = new();

    protected ListLogger<EodRunning> RunLog { get; } = new();

    /// <summary>A tick with these steps.</summary>
    protected EodTick Eod(TimeSpan? lockTimeout = null, params IEodStep[] steps) =>
        new(EodStore.Contexts(Database.Core), Reading, RequestsForEod(), Running(lockTimeout, steps), Meter.Factory, EodLog);

    protected RunRecord RunRecord(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), EodStore.Contexts(Database.Core, lockTimeout), Clock);

    /// <summary>What makes a run with these steps.</summary>
    protected EodRunning Running(TimeSpan? lockTimeout, params IEodStep[] steps) => new(Closing(lockTimeout), RunRecord(lockTimeout), new EodSteps(steps), Meter.Factory, RunLog);

    /// <summary>Makes a run of the date with these steps, past the EOD lock.</summary>
    protected Task<EodRunOutcome> Run(BusinessDate date, params IEodStep[] steps) => Running(null, steps).Run(date, CancellationToken.None, CancellationToken.None);

    /// <summary>The posting step, with two GL accounts of the test's own.</summary>
    protected async Task<PostingStep> Posting(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), Engine(), await Cash(), await Capital());

    protected ListLogger<BooksProving> ProvingLog { get; } = new();

    /// <summary>The use case that proves the books.</summary>
    protected BooksProving Proving(TimeSpan? lockTimeout = null)
    {
        var trialBalances = new TrialBalanceReading(Transactions(lockTimeout));
        return new BooksProving(
            Transactions(lockTimeout), trialBalances, new SubledgerComparing(Transactions(lockTimeout), trialBalances, new AccountTotalsReading()), Taking, Clock, Meter.Factory, ProvingLog);
    }

    /// <summary>What makes the interest payments of a date.</summary>
    protected Paying Paying(TimeSpan? lockTimeout = null) => new(
        Transactions(lockTimeout), InterestStore.Contexts(Database.Core), Rates, Accounts, new TaxAssessing(new HeldTaxDataReading(InterestStore.Contexts(Database.Core)), new NewZealandTaxRule()),
        new BankPostings(Taking, Engine(), new PostingReading(LedgerStore.Contexts(Database.Core))), new BackDatedLinesReading(LedgerStore.Contexts(Database.Core)), Clock, Meter.Factory, NullLogger<Paying>.Instance);

    /// <summary>What makes the accruals of a date.</summary>
    protected Accruing Accruing(TimeSpan? lockTimeout = null) =>
        new(Transactions(lockTimeout), InterestStore.Contexts(Database.Core), Rates, Accounts, Engine(), Meter.Factory, NullLogger<Accruing>.Instance);

    /// <summary>What makes the interest adjustments of a date.</summary>
    protected Adjusting Adjusting(TimeSpan? lockTimeout = null) => new(
        Transactions(lockTimeout), InterestStore.Contexts(Database.Core), Rates, Accounts, new BackDatedLinesReading(LedgerStore.Contexts(Database.Core)),
        new ManyAccountSumsReading(LedgerStore.Contexts(Database.Core)), Engine(), Meter.Factory, NullLogger<Adjusting>.Instance);

    private RatesReading Rates => new(ProductsStore.Contexts(Database.Core), DayCounts.OfTheNewCore);

    private AccountsWithProductsReading Accounts => new(AccountsStore.Contexts(Database.Core));

    /// <summary>What makes dormant the accounts of a date.</summary>
    protected MakingDormant MakingDormant(TimeSpan? lockTimeout = null) => new(
        Transactions(lockTimeout), AccountsStore.Contexts(Database.Core), new ProductReading(ProductsStore.Contexts(Database.Core)), Accounts, Clock, Meter.Factory,
        NullLogger<MakingDormant>.Instance);

    /// <summary>The steps of the list that the hosts compose.</summary>
    protected IEodStep[] OfTheHosts(TimeSpan? lockTimeout = null) =>
        [.. EodSteps.OfTheBank(Paying(lockTimeout), Accruing(lockTimeout), Adjusting(lockTimeout), MakingDormant(lockTimeout), Proving(lockTimeout)).List];

    /// <summary>What the record has for a date that a run closed with the list of the hosts, by the counts of its steps.</summary>
    protected static IReadOnlyList<(string Step, long? Counted)> FiveSteps(long? paid = 0, long? accrued = 0, long? adjusted = 0, long? dormant = 0, long? proved = 0) =>
        [("payInterest", paid), ("accrueInterest", accrued), ("adjustInterest", adjusted), ("makeDormant", dormant), ("proveBooks", proved)];

    /// <summary>Records that every step of the hosts' list before the proof step has ended for the date, so that its run stands there.</summary>
    protected async Task EndTheStepsBeforeTheProof(BusinessDate date)
    {
        foreach (var name in new[] { "payInterest", "accrueInterest", "adjustInterest", "makeDormant" }.Select(StepName.Of))
        {
            await RunRecord().Begin(date, name, CancellationToken.None);
            await RunRecord().End(date, name, StepCount.Of(0), CancellationToken.None);
        }
    }

    /// <summary>The read of a run, with the list of these steps.</summary>
    protected RunReading RunReading(params IEodStep[] steps) => new(Transactions(), Reading, new EodSteps(steps));

    /// <summary>The proof runs, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<ProofRunRecord>> ProofRuns()
    {
        await using var context = AccountsStore.Contexts(Database.Core).Create();
        return await context.ProofRuns.AsNoTracking().OrderBy(row => row.ProofRunId).ToListAsync();
    }

    /// <summary>The rows of the record, in the order of the step ids. A step that has not ended has no count and no end.</summary>
    protected async Task<IReadOnlyList<RecordedStep>> Recorded()
    {
        await using var context = EodStore.Contexts(Database.Core).Create();
        var ends = await context.StepsEnded.AsNoTracking().ToDictionaryAsync(row => row.EodStepId);
        return
        [
            .. (await context.StepsBegun.AsNoTracking().OrderBy(row => row.EodStepId).ToListAsync())
                .Select(row => new RecordedStep(row.BusinessDate, row.Step, row.BegunAt, ends.GetValueOrDefault(row.EodStepId)?.Counted, ends.GetValueOrDefault(row.EodStepId)?.EndedAt)),
        ];
    }

    /// <summary>The steps of the record, with their counts, in the order of the step ids.</summary>
    protected async Task<IReadOnlyList<(string Step, long? Counted)>> RecordedOf(BusinessDate date) =>
        [.. (await Recorded()).Where(row => row.Date == date).Select(row => (row.Step, row.Counted))];

    /// <summary>The booking date of each posting that the posting step made for the date, by page. Null for a page that is not posted.</summary>
    protected async Task<IReadOnlyList<BusinessDate?>> PostedFor(BusinessDate date)
    {
        var pages = new List<BusinessDate?>();
        for (var page = 1; page <= PostingStep.Pages; page++)
        {
            pages.Add((await Row(PostingStep.Reference(date, page)))?.BookingDate);
        }

        return pages;
    }

    /// <summary>The business date and its state.</summary>
    protected async Task<(BusinessDate Date, BusinessDateState State)> Stands()
    {
        var current = (await Picture()).Current!;
        return (current.Date, current.State);
    }

    /// <summary>What a run gives that stopped at a step.</summary>
    protected static EodRunOutcome Stopped(string step, StoppedReason reason) => new EodRunOutcome.Stopped(StepName.Of(step), reason);

    /// <summary>What a run gives that closed the day before this one.</summary>
    protected static EodRunOutcome Closed(BusinessDate next) => new EodRunOutcome.Closed(next);

    /// <summary>What taking the business date answers while the date is closing.</summary>
    protected async Task IsClosing(BusinessDate date)
    {
        Assert.That(await Stands(), Is.EqualTo((date, BusinessDateState.Closing)));
        Assert.That(
            await Take(),
            Is.EqualTo(new UseCaseOutcome<TakeBusinessDateOutcome>.Done(new TakeBusinessDateOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing, date))));
    }
}

/// <summary>A step of a business date, as the two tables of the record have it.</summary>
public sealed record RecordedStep(BusinessDate Date, string Step, DateTimeOffset BegunAt, long? Counted, DateTimeOffset? EndedAt);
