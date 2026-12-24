using MyBank.Platform.Tests.Support;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>
/// CL1 R2 and R4: a lock that a transaction owns, in shared and in exclusive mode, and one that is not granted. Each test has a
/// lock of its own: they run at once.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class LockModeTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private readonly string _name = $"{Guid.NewGuid():N}";
    private TestDatabase _database = null!;

    [SetUp]
    public async Task OpenTheStore() => _database = await TestRun.SharedDatabase();

    [Test]
    public async Task Two_transactions_hold_it_in_shared_mode_at_once()
    {
        await using var first = new Holder(Contexts(), _name, TransactionLockMode.Shared);
        await using var second = new Holder(Contexts(), _name, TransactionLockMode.Shared);

        await first.Holds();
        await second.Holds();

        Assert.That(await Locks.Waiting(_database, _name), Is.Zero);
    }

    [Test]
    public async Task Exclusive_waits_for_shared_and_later_shared_waits_behind_exclusive()
    {
        await using var first = new Holder(Contexts(), _name, TransactionLockMode.Shared);
        await first.Holds();

        await using var second = new Holder(Contexts(), _name, TransactionLockMode.Exclusive);
        await Locks.UntilWaiting(_database, _name, 1);
        await using var third = new Holder(Contexts(), _name, TransactionLockMode.Shared);
        await Locks.UntilWaiting(_database, _name, 2);
        Assert.That((second.HasIt, third.HasIt), Is.EqualTo((false, false)));

        await first.LetGo();
        await second.Holds();
        Assert.That(third.HasIt, Is.False, "it waits behind the exclusive request");

        await second.LetGo();
        await third.Holds();
    }

    [Test]
    public async Task Asked_for_with_a_wait_of_the_callers_a_lock_that_is_held_is_not_granted_and_the_transaction_goes_on()
    {
        await using var held = new Holder(Contexts(), _name, TransactionLockMode.Exclusive);
        await held.Holds();
        var runs = 0;

        var outcome = await Contexts().Run(
            async (context, token) =>
            {
                runs++;
                var granted = await TransactionLock.TryTake(context, _name, TimeSpan.FromMilliseconds(100), token);
                return (granted, Feeds: await Feeds(context, token));
            },
            CancellationToken.None);

        Assert.That(((UseCaseOutcome<(bool Granted, int Feeds)>.Done)outcome).Value.Granted, Is.False);
        Assert.That(runs, Is.EqualTo(1));
    }

    [Test]
    public async Task A_lock_that_is_never_granted_runs_the_use_case_three_times_and_gives_try_again_later()
    {
        await using var held = new Holder(Contexts(), _name, TransactionLockMode.Exclusive);
        await held.Holds();
        var runs = 0;

        var outcome = await Contexts(TimeSpan.FromMilliseconds(200)).Run(
            async (context, token) =>
            {
                runs++;
                await TransactionLock.Take(context, _name, TransactionLockMode.Shared, token);
                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.TryAgainLater()));
        Assert.That(runs, Is.EqualTo(3));
    }

    [Test]
    public async Task A_lock_that_is_let_go_after_the_first_run_is_granted_on_the_second()
    {
        await using var held = new Holder(Contexts(), _name, TransactionLockMode.Exclusive);
        await held.Holds();
        var runs = 0;

        var outcome = await Contexts(TimeSpan.FromMilliseconds(200)).Run(
            async (context, token) =>
            {
                if (++runs == 2)
                {
                    await held.LetGo();
                }

                await TransactionLock.Take(context, _name, TransactionLockMode.Shared, token);
                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(2)));
    }

    /// <summary>R4: sp_getapplock answers -3 to the victim of a deadlock, and raises no error.</summary>
    [Test]
    public async Task Of_two_use_cases_that_deadlock_on_two_locks_both_end_well_and_one_was_run_twice()
    {
        // The deadlock monitor finds the deadlock before a lock time-out this long.
        var contexts = Contexts(Soon);
        using var bothHold = new Barrier(2);

        async Task<int> Both(string one, string other)
        {
            var runs = 0;
            var outcome = await contexts.Run(
                async (context, token) =>
                {
                    runs++;
                    await TransactionLock.Take(context, one, TransactionLockMode.Exclusive, token);
                    if (runs == 1)
                    {
                        await Task.Run(() => bothHold.SignalAndWait(Soon), token);
                    }

                    await TransactionLock.Take(context, other, TransactionLockMode.Exclusive, token);
                    return runs;
                },
                CancellationToken.None);
            return outcome is UseCaseOutcome<int>.Done done ? done.Value : 0;
        }

        var runs = await Task.WhenAll(Both(_name + "-a", _name + "-b"), Both(_name + "-b", _name + "-a"));

        Assert.That(runs.Order(), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public async Task A_lock_is_let_go_when_its_transaction_rolls_back()
    {
        Assert.That(
            () => Contexts().Run<int>(
                async (context, token) =>
                {
                    await TransactionLock.Take(context, _name, TransactionLockMode.Exclusive, token);
                    throw new FormatException("its own");
                },
                CancellationToken.None),
            Throws.InstanceOf<FormatException>());

        var next = await Contexts().Run((context, token) => TransactionLock.TryTake(context, _name, TimeSpan.Zero, token), CancellationToken.None);

        Assert.That(next, Is.EqualTo(new UseCaseOutcome<bool>.Done(true)));
    }

    private ModuleContexts<StoreContext> Contexts(TimeSpan? lockTimeout = null) =>
        new(_database.Channels, options => new StoreContext(options), lockTimeout ?? Soon);

    private static Task<int> Feeds(StoreContext context, CancellationToken token) =>
        Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(context.Feeds, token);

    /// <summary>A use case that takes the lock and holds it until the test says so.</summary>
    private sealed class Holder : IAsyncDisposable
    {
        private readonly TaskCompletionSource _has = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _letGo = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Task _run;

        public Holder(ModuleContexts<StoreContext> contexts, string name, TransactionLockMode mode) =>
            _run = contexts.Run(
                async (context, token) =>
                {
                    await TransactionLock.Take(context, name, mode, token);
                    _has.TrySetResult();
                    await _letGo.Task;
                    return true;
                },
                CancellationToken.None);

        public bool HasIt => _has.Task.IsCompleted;

        /// <summary>Waits until it has the lock, or fails as its use case did.</summary>
        public async Task Holds()
        {
            await (await Task.WhenAny(_has.Task, _run)).WaitAsync(Soon);
            Assert.That(HasIt, Is.True);
        }

        /// <summary>Ends the use case, which commits.</summary>
        public async Task LetGo()
        {
            _letGo.TrySetResult();
            await _run.WaitAsync(Soon);
        }

        public async ValueTask DisposeAsync()
        {
            _letGo.TrySetResult();
            try
            {
                await _run.WaitAsync(Soon);
            }
            catch (NotImplementedException)
            {
                // The test has failed on it already.
            }
        }
    }
}
