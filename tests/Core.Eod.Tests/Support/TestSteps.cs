using System.Collections.Concurrent;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Tests.Support;

/// <summary>A step that notes each time it is run, and ends with a count that the test gives.</summary>
public sealed class CountingStep(string name = "count", long count = 7) : IEodStep
{
    private readonly ConcurrentQueue<BusinessDate> _runs = new();

    public StepName Name { get; } = StepName.Of(name);

    /// <summary>The dates that it was run for, in the order of the runs.</summary>
    public IReadOnlyList<BusinessDate> Runs => [.. _runs];

    /// <summary>What the test does while the step is run, when it does anything.</summary>
    public Func<Task>? Meanwhile { get; set; }

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        _runs.Enqueue(date);
        await (Meanwhile?.Invoke() ?? Task.CompletedTask);
        cancellationToken.ThrowIfCancellationRequested();
        return new StepOutcome.Ended(StepCount.Of(count));
    }
}

/// <summary>
/// A step of three pages. Page <c>n</c> makes one GL posting for the close of the date, of NZD <c>n</c>.00, under a reference that names the date
/// and <c>n</c>, in a module transaction of its own. Its count is 3.
/// </summary>
public sealed class PostingStep(ModuleTransactions transactions, PostingEngine engine, GlAccountNumber debit, GlAccountNumber credit, string name = "post") : IEodStep
{
    public const int Pages = 3;

    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private readonly ConcurrentQueue<BusinessDate> _runs = new();

    public StepName Name { get; } = StepName.Of(name);

    /// <summary>The GL account that each page debits.</summary>
    public GlAccountNumber Debited => debit;

    /// <summary>The dates that it was run for, in the order of the runs.</summary>
    public IReadOnlyList<BusinessDate> Runs => [.. _runs];

    /// <summary>The page before which it throws, or none, for each date.</summary>
    public Func<BusinessDate, int?> ThrowsBefore { get; set; } = _ => null;

    /// <summary>Whether it answers "try again later" after its last page.</summary>
    public bool EndsNot { get; set; }

    /// <summary>The page before which it waits for the test, once, or none.</summary>
    public WaitingPage? Waits { get; set; }

    /// <summary>What the test does after the last page, when it does anything.</summary>
    public Func<Task>? AfterTheLastPage { get; set; }

    public static PostingReference Reference(BusinessDate date, int page) => PostingReference.Of($"TEST-{date}-{page}");

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        _runs.Enqueue(date);
        for (var page = 1; page <= Pages; page++)
        {
            if (stopAsked.IsCancellationRequested)
            {
                return new StepOutcome.StopAsked();
            }

            if (ThrowsBefore(date) == page)
            {
                throw new InvalidOperationException($"The posting step fails before page {page}.");
            }

            if (Waits is { } waits && waits.Page == page)
            {
                await waits.Wait().WaitAsync(Soon, cancellationToken);
            }

            if (await Post(date, page, cancellationToken) is UseCaseOutcome<PostingOutcome>.TryAgainLater)
            {
                return new StepOutcome.TryAgainLater();
            }
        }

        await (AfterTheLastPage?.Invoke() ?? Task.CompletedTask);
        return EndsNot ? new StepOutcome.TryAgainLater() : new StepOutcome.Ended(StepCount.Of(Pages));
    }

    private async Task<UseCaseOutcome<PostingOutcome>> Post(BusinessDate date, int page, CancellationToken cancellationToken)
    {
        var amount = Money.Of(page, Currency.FromCode("NZD"));
        var asked = new PostingAsked(
            Reference(date, page), PostingKind.Movement, ValueDate: null, AskedBy.Of("eod"), null,
            [PostingLine.Of(debit, Side.Debit, amount), PostingLine.Of(credit, Side.Credit, amount)]);
        var run = await transactions.RecordOnce((transaction, token) => engine.PostForTheClose(transaction, asked, date, token), cancellationToken);
        return run is UseCaseOutcome<PostingOutcome>.Done { Value: not (PostingOutcome.Posted or PostingOutcome.AlreadyPosted) and var outcome }
            ? throw new InvalidOperationException($"Page {page} of the posting step gave {outcome}.")
            : run;
    }
}

/// <summary>A page before which a step waits, the first time that it comes there, until the test lets it go on.</summary>
public sealed class WaitingPage(int page)
{
    private readonly TaskCompletionSource _came = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _goOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _times;

    public int Page { get; } = page;

    /// <summary>Is done when the step has come to the page.</summary>
    public Task Came => _came.Task.WaitAsync(TimeSpan.FromSeconds(30));

    public void GoOn() => _goOn.TrySetResult();

    internal Task Wait()
    {
        if (Interlocked.Increment(ref _times) > 1)
        {
            return Task.CompletedTask;
        }

        _came.TrySetResult();
        return _goOn.Task;
    }
}

/// <summary>A step of the bank that another run overtakes: what the test does in the meantime is done before its work begins.</summary>
public sealed class OvertakenStep(IEodStep step, Func<Task> meanwhile) : IEodStep
{
    public StepName Name => step.Name;

    public async Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        await meanwhile();
        return await step.Run(date, stopAsked, cancellationToken);
    }
}

/// <summary>A step that throws until the test says otherwise.</summary>
public sealed class FailingStep(string name = "fail") : IEodStep
{
    public StepName Name { get; } = StepName.Of(name);

    public bool Passes { get; set; }

    public Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        Passes ? Task.FromResult<StepOutcome>(new StepOutcome.Ended(StepCount.Of(0))) : throw new InvalidOperationException("The failing step fails.");
}

/// <summary>A step that answers "try again later" a number of times, and then ends.</summary>
public sealed class SlowStep(int times, string name = "slow") : IEodStep
{
    private int _left = times;

    public StepName Name { get; } = StepName.Of(name);

    public Task<StepOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        Task.FromResult<StepOutcome>(_left-- > 0 ? new StepOutcome.TryAgainLater() : new StepOutcome.Ended(StepCount.Of(0)));
}
