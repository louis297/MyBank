using System.Data.Common;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1, "Rules", with R19 and R25: what it is that the core's store failed, and what it is when the caller has cancelled.</summary>
public sealed class StoreFailureTests
{
    private const string Text = "a text that no answer holds";

    private static readonly Exception[] Failures =
    [
        new OfTheDatabase(),
        new TimeoutException(Text),
        new InvalidOperationException(Text, new OfTheDatabase()),
        new InvalidOperationException(Text, new InvalidOperationException(Text, new TimeoutException(Text))),
    ];

    [TestCase(0, nameof(OfTheDatabase))]
    [TestCase(1, nameof(TimeoutException))]
    [TestCase(2, nameof(OfTheDatabase))]
    [TestCase(3, nameof(TimeoutException))]
    public async Task An_exception_of_the_database_is_a_store_that_failed_also_as_the_cause_of_another(int failure, string type) =>
        Assert.That(
            await StoreFailure.Answered(() => Task.FromException<string>(Failures[failure]), reason => reason, CancellationToken.None),
            Is.EqualTo($"The store of the new core failed: {type}"));

    [Test]
    public void Any_other_exception_is_a_fault()
    {
        var fault = new InvalidOperationException(Text, new ArgumentException(Text));

        Assert.That(async () => await StoreFailure.Answered(() => Task.FromException<string>(fault), reason => reason, CancellationToken.None), Throws.Exception.SameAs(fault));
    }

    /// <summary>A client of a database tells of a cancellation by an exception of its own. The caller has asked for no answer, and is given none.</summary>
    [Test]
    public void A_call_that_is_cancelled_while_it_runs_is_cancelled_whatever_the_database_made_of_it([Range(0, 3)] int failure)
    {
        using var caller = new CancellationTokenSource();

        Assert.That(async () => await StoreFailure.Answered(CancelledMeanwhile, reason => reason, caller.Token), Throws.InstanceOf<OperationCanceledException>());

        async Task<string> CancelledMeanwhile()
        {
            await caller.CancelAsync();
            throw Failures[failure];
        }
    }

    [Test]
    public async Task A_call_that_ends_well_gives_what_it_gave() =>
        Assert.That(await StoreFailure.Answered(() => Task.FromResult("an answer"), reason => reason, CancellationToken.None), Is.EqualTo("an answer"));

    private sealed class OfTheDatabase() : DbException(Text);
}
