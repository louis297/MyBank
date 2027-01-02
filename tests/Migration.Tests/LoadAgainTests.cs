using System.Collections.Concurrent;
using MyBank.Migration.Loading;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R19 and R37: a load that was stopped and goes on, a batch that comes twice, and two loads at once. The books are those of a load that never stopped.</summary>
public sealed class LoadAgainTests : LoadFixture
{
    /// <summary>What a load of the small package asks of the core in pages of three: as LoadTests lists it.</summary>
    private const int CallsOfALoad = 19;

    private static readonly PageSizes OfThree = new(3, 3, 5_000);

    /// <summary>The books of a load in pages of three that was never stopped. One core is made for all the tests of this class.</summary>
    private static readonly Lazy<Task<IReadOnlyList<string>>> NeverStopped = new(LoadInOneGo);

    [Test]
    public async Task The_same_package_after_its_batch_has_ended_is_refused_and_no_page_is_asked_for()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        var books = await Books.Of(Database.Core);
        Calls? calls = null;

        Assert.That(await LoadAgain(Folder, around: core => calls = new Calls(core)), Is.EqualTo(1));

        Assert.That(ErrorLines[^1], Does.StartWith("batch 1: batchLoaded").And.Contain("2026-12-06").And.Contain("reconcile"));
        Assert.That(calls!.Asked, Is.EqualTo(new[] { "begin" }));
        Assert.That(OutputLines, Has.Length.EqualTo(6), "what the package is, what each migration transit account holds, and nothing that was done");
        Assert.That(OutputLines[4..], Is.EqualTo(new[] { "transit NZD 1090-NZD 0", "transit USD 1090-USD 0" }));
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(books));
    }

    /// <summary>R20: a load that was killed once its batch had ended never said what the migration transit accounts hold. The next one says it, with the same exit code.</summary>
    [Test]
    public async Task A_package_that_does_not_balance_says_so_each_time_that_it_is_loaded_again()
    {
        await Make();
        var package = SmallPackage.Write();
        package.Records["gl-balances.jsonl"].Remove(package.GlBalance("1010-NZD"));
        Assert.That(await Load(package, sizes: OfThree, around: core => new Calls(core, after: Kill(CallsOfALoad - 1))), Is.EqualTo(1));
        Assert.That((Output.Contains("transit", StringComparison.Ordinal), ErrorLines[^1]), Is.EqualTo((false, "load failed: KilledException")));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.BatchEnded"), Is.EqualTo(new[] { "1" }));

        Assert.That(await LoadAgain(Folder), Is.EqualTo(3));

        Assert.That(OutputLines[4..], Is.EqualTo(new[] { "transit NZD 1090-NZD 122093.29", "transit USD 1090-USD 0" }));
        Assert.That(ErrorLines[^1], Does.StartWith("batch 1: batchLoaded").And.Contain("reconcile"));

        // The settings are not looked at for a batch that is refused, so a currency may be without its account.
        Variables.Remove("Migration__TransitAccounts__USD");
        Assert.That(await LoadAgain(Folder), Is.EqualTo(3));
        Assert.That(OutputLines[4..], Is.EqualTo(new[] { "transit NZD 1090-NZD 122093.29" }));
    }

    /// <summary>R13: what the core lacks for a load, its business date among it, is not asked of a batch that no load can go on with.</summary>
    [Test]
    public async Task Once_the_date_of_the_load_is_closed_a_batch_that_ended_is_still_refused_as_loaded_and_another_package_as_another()
    {
        await Make();
        Assert.That(await Load(), Is.Zero, Error);
        await Database.MoveTheBusinessDateOn(1);

        Assert.That(await LoadAgain(Folder), Is.EqualTo(1));
        Assert.That(ErrorLines[^1], Does.StartWith("batch 1: batchLoaded").And.Contain("2026-12-06"));
        Assert.That(Error, Does.Not.Contain("notTheDayBefore"));

        var other = SmallPackage.Write();
        other.Customer(SmallPackage.Person)["name"] = "David Whyte";
        Assert.That(await Load(other), Is.EqualTo(1));
        Assert.That(ErrorLines[^1], Does.StartWith("batch 1: otherPackage"));
        Assert.That(Error, Does.Not.Contain("notTheDayBefore"));
    }

    [TestCase(CallsOfALoad, TestName = "Another_package_under_the_number_of_a_batch_that_ended_is_refused")]
    [TestCase(10, TestName = "Another_package_under_the_number_of_a_batch_that_stopped_is_refused")]
    public async Task Another_package_under_the_same_number_is_refused(int stoppedAfter)
    {
        await Make();
        await Load(sizes: OfThree, around: core => new Calls(core, after: Kill(stoppedAfter)));
        var books = await Books.Of(Database.Core);
        var other = SmallPackage.Write();
        other.Customer(SmallPackage.Person)["name"] = "David Whyte";

        Calls? calls = null;
        Assert.That(await Load(other, around: core => calls = new Calls(core)), Is.EqualTo(1));

        Assert.That(ErrorLines[^1], Does.StartWith("batch 1: otherPackage"));
        Assert.That(calls!.Asked, Is.EqualTo(new[] { "begin" }));
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(books));
    }

    [Test]
    public async Task A_load_that_was_stopped_after_two_pages_of_accounts_goes_on()
    {
        await Make();
        Assert.That(await Load(sizes: OfThree, around: core => new Calls(core, after: Kill(10))), Is.EqualTo(1));
        Assert.That(await Rows("SELECT COUNT(*) FROM core.Account"), Is.EqualTo(new[] { "6" }));

        Assert.That(await LoadAgain(Folder, OfThree), Is.Zero, Error);

        Assert.That(OutputLines[4..], Is.EqualTo(new[]
        {
            "batch going-on", "customers 0 6", "tax-data 0 5", "accounts 4 6", "gl-balances 6 0", "batch ended", "transit NZD 1090-NZD 0", "transit USD 1090-USD 0",
        }));
    }

    /// <summary>R37: a kill between any two transactions, and the same load again.</summary>
    [Test]
    public async Task A_load_that_is_stopped_after_any_of_its_calls_and_run_again_leaves_the_books_of_one_that_never_stopped([Range(1, CallsOfALoad)] int stoppedAfter)
    {
        await Make();
        Calls? calls = null;
        Assert.That(await Load(sizes: OfThree, around: core => calls = new Calls(core, after: Kill(stoppedAfter))), Is.EqualTo(1));
        Assert.That((calls!.Asked.Count, ErrorLines[^1]), Is.EqualTo((stoppedAfter, "load failed: KilledException")));

        var exit = await LoadAgain(Folder, OfThree);

        // After the last call the batch has ended, and there is nothing to go on with.
        Assert.That(exit, Is.EqualTo(stoppedAfter == CallsOfALoad ? 1 : 0), Error);
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(await NeverStopped.Value));
    }

    /// <summary>R19 and R37: the two ask for the same thing at the same moment, call for call.</summary>
    [Test]
    public async Task Two_loads_of_one_package_at_once_leave_the_books_of_one()
    {
        await Make();
        var folder = SmallPackage.Write().Write(Folder);
        var meetings = new ConcurrentDictionary<int, Meeting>();
        LoadSetup Setup() => new(OfThree, core => new Calls(core, before: call => meetings.GetOrAdd(call, _ => new Meeting()).Arrive()));

        var ran = await Task.WhenAll(Result(Setup(), "load", folder), Result(Setup(), "load", folder));

        Assert.That(ran.Select(its => its.Exit), Is.EqualTo(new[] { 0, 0 }), ran[0].Error + ran[1].Error);
        Assert.That(meetings, Has.Count.EqualTo(CallsOfALoad));
        Assert.That(await Books.Of(Database.Core), Is.EqualTo(await NeverStopped.Value));
        foreach (var (kind, records) in new[] { ("customers", 6), ("tax-data", 5), ("accounts", 10), ("gl-balances", 6) })
        {
            var counts = ran.Select(its => its.Output.Split('\n').Single(line => line.StartsWith($"{kind} ", StringComparison.Ordinal)).Split(' ')[1..].Select(int.Parse).ToArray()).ToArray();
            Assert.That((counts[0][0] + counts[1][0], counts[0][1] + counts[1][1]), Is.EqualTo((records, records)), $"{kind}: each was written by one of them and found by the other");
        }
    }

    private static Func<int, Task> Kill(int after) => call => call == after ? throw new KilledException() : Task.CompletedTask;

    private static async Task<IReadOnlyList<string>> LoadInOneGo()
    {
        var folder = Directory.CreateTempSubdirectory("mybank-load-").FullName;
        try
        {
            await using var core = await new CoreToLoad().Make();
            await using var error = new StringWriter();
            var variables = VariablesFor(core);
            var exit = await Command.Run(
                ["load", SmallPackage.Write().Write(Path.Combine(folder, "package"))], variables, TextWriter.Null, error, TimeProvider.System, new LoadSetup(OfThree, its => its));
            return exit == 0 ? await Books.Of(core.Core) : throw new InvalidOperationException($"The load that never stops gave {exit}: {error}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A moment at which two loads are to be at once. The first to come waits for the second, and not for ever.</summary>
    private sealed class Meeting
    {
        private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public Task Arrive()
        {
            if (Interlocked.Increment(ref _arrived) == 2)
            {
                _both.SetResult();
            }

            return _both.Task.WaitAsync(TimeSpan.FromMinutes(1));
        }
    }
}
