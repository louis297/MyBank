using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>MG5 R9 to R12: the record of a batch: that it was begun, that it ended, and the read of it.</summary>
public sealed class BatchTests : LedgerFixture
{
    private static readonly BusinessDate TheDate = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate TheDayBefore = BusinessDate.Of(2026, 12, 5);
    private static readonly BatchNumber One = BatchNumber.Of(1);
    private static readonly PackageName Mine = PackageName.Of("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");
    private static readonly PackageName Another = PackageName.Of(new string('f', 64));
    private static readonly AskedBy Load = AskedBy.Of("load");

    private ListLogger<BatchBeginning> BeginningLog { get; } = new();

    private ListLogger<BatchEnding> EndLog { get; } = new();

    [Test]
    public async Task A_batch_is_begun_once_and_the_read_gives_what_was_kept()
    {
        await Start();
        Assert.That(await Read(), Is.Null, "there is no such batch");

        Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.Begun(TheDate)));

        var begun = new Batch(One, Mine, TheDayBefore, new BatchStep(TheDate, Load, Afternoon), Ended: null);
        Assert.That(await Read(), Is.EqualTo(begun));
        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.AlreadyBegun(TheDate)));
        Assert.That(await Read(), Is.EqualTo(begun), "nothing is written");
        Assert.That(await Read(BatchNumber.Of(2)), Is.Null);
        Assert.That(BeginningLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Began the batch 1 as at 2026-12-05 with the package 0123456789ab, which load asked for."),
            (LogLevel.Information, "The batch 1 goes on with the package 0123456789ab, which load asked for."),
        }));
    }

    [Test]
    public async Task A_batch_ends_once_and_its_number_loads_nothing_more()
    {
        await Start();
        await Begin();
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.Ended(TheDate)));

        Assert.That((await Read())?.Ended, Is.EqualTo(new BatchStep(TheDate, Load, Afternoon.AddMinutes(1))));
        Assert.That(EndLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Ended the batch 1 with the package 0123456789ab, which load asked for."),
        }));
        foreach (var later in new[] { false, true })
        {
            if (later)
            {
                await Close(TheDate);
            }

            Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.AlreadyEnded(TheDate)));
            Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.Refused(new BatchRefusal.BatchLoaded(TheDate))));
        }

        Assert.That(BeginningLog.At(LogLevel.Warning).Select(entry => entry.Message), Is.EqualTo(Enumerable.Repeat("Refused the batch 1 with the package 0123456789ab: batchLoaded.", 2)));
    }

    /// <summary>What another package is told does not hang on the state of the business date.</summary>
    [Test]
    public async Task Another_package_and_another_day_as_at_are_refused_under_the_number()
    {
        await Start();
        await Begin();
        var refused = new BeginBatchOutcome.Refused(new BatchRefusal.OtherPackage());

        Assert.That(await Begin(Another), Is.EqualTo(refused));
        Assert.That(await Begin(asAt: BusinessDate.Of(2026, 12, 4)), Is.EqualTo(refused));
        Assert.That(await End(Another), Is.EqualTo(new EndBatchOutcome.Refused(new BatchRefusal.OtherPackage())));
        await End();
        Assert.That(await Begin(Another), Is.EqualTo(refused), "also when the batch has ended");
        Assert.That(await End(Another), Is.EqualTo(new EndBatchOutcome.Refused(new BatchRefusal.OtherPackage())));
        await Closing().Start(TheDate, CancellationToken.None);
        Assert.That(await Begin(Another), Is.EqualTo(refused), "also while the date is closing");

        var warnings = BeginningLog.At(LogLevel.Warning).Select(entry => entry.Message).Concat(EndLog.At(LogLevel.Warning).Select(entry => entry.Message)).ToList();
        Assert.That(warnings, Has.Count.EqualTo(6).And.Contain("Refused the batch 1 with the package ffffffffffff: otherPackage."));
        Assert.That(
            BeginningLog.Entries.Select(entry => entry.Message).Concat(EndLog.Entries.Select(entry => entry.Message)),
            Has.None.Contains("0123456789abc").And.None.Contains(new string('f', 13)), "no more than twelve digits of a package");
    }

    [Test]
    public async Task A_batch_that_does_not_hold_as_at_the_day_before_the_business_date_is_not_begun()
    {
        await Start();

        foreach (var asAt in new[] { BusinessDate.Of(2026, 12, 4), TheDate })
        {
            Assert.That(await Begin(asAt: asAt), Is.EqualTo(new BeginBatchOutcome.Refused(new BatchRefusal.NotTheDayBefore(TheDate))));
        }

        Assert.That(await Read(), Is.Null);
        Assert.That(BeginningLog.Entries, Has.Count.EqualTo(2).And.All.Property("Level").EqualTo(LogLevel.Information));
    }

    /// <summary>ADR 0010, Consequences: a load has one business date to finish in.</summary>
    [Test]
    public async Task A_batch_that_has_not_ended_cannot_go_on_once_its_business_date_is_closed()
    {
        await Start();
        await Begin();
        await Close(TheDate);

        Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.Refused(new BatchRefusal.NotTheDayBefore(TheDate.AddDays(1)))));
        Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.Refused(new BatchRefusal.NotTheDayBefore(TheDate.AddDays(1)))));
        Assert.That((await Read())?.Ended, Is.Null);
    }

    [Test]
    public async Task While_the_core_takes_no_business_a_batch_is_to_be_tried_again_later()
    {
        await Start();
        await Begin();
        await Closing().Start(TheDate, CancellationToken.None);

        Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.TryAgainLater()));
        Assert.That(await Begin(number: BatchNumber.Of(2)), Is.EqualTo(new BeginBatchOutcome.TryAgainLater()));
        Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.TryAgainLater()));
        Assert.That(await Read(BatchNumber.Of(2)), Is.Null);
    }

    [Test]
    public async Task In_a_core_with_no_business_date_a_batch_is_to_be_tried_again_later()
    {
        await Empty();

        Assert.That(await Begin(), Is.EqualTo(new BeginBatchOutcome.TryAgainLater()));
        Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.Refused(new BatchRefusal.NotBegun())));
    }

    [Test]
    public async Task A_batch_that_was_not_begun_does_not_end()
    {
        await Start();

        Assert.That(await End(), Is.EqualTo(new EndBatchOutcome.Refused(new BatchRefusal.NotBegun())));
        Assert.That(await Read(), Is.Null);
    }

    [Test]
    public async Task Of_two_requests_at_once_one_begins_the_batch_and_the_other_finds_it()
    {
        await Start();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Begin(time: meeting), () => Begin(time: meeting));

        Assert.That(outcomes, Is.EquivalentTo(new BeginBatchOutcome[] { new BeginBatchOutcome.Begun(TheDate), new BeginBatchOutcome.AlreadyBegun(TheDate) }));
    }

    [Test]
    public async Task Of_two_packages_at_once_one_begins_the_batch_and_the_other_is_refused()
    {
        await Start();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Begin(Mine, time: meeting), () => Begin(Another, time: meeting));

        Assert.That(outcomes, Is.EquivalentTo(new BeginBatchOutcome[] { new BeginBatchOutcome.Begun(TheDate), new BeginBatchOutcome.Refused(new BatchRefusal.OtherPackage()) }));
        Assert.That((await Read())?.Package, Is.EqualTo(outcomes[0] is BeginBatchOutcome.Begun ? Mine : Another));
    }

    [Test]
    public async Task Of_two_requests_at_once_one_ends_the_batch_and_the_other_finds_it_ended()
    {
        await Start();
        await Begin();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => End(time: meeting), () => End(time: meeting));

        Assert.That(outcomes, Is.EquivalentTo(new EndBatchOutcome[] { new EndBatchOutcome.Ended(TheDate), new EndBatchOutcome.AlreadyEnded(TheDate) }));
    }

    /// <summary>R12: the core decides nothing by a batch number but what a repeat is told, so what is taken on needs no record of its batch.</summary>
    [Test]
    public async Task A_customer_is_taken_on_under_a_batch_that_was_never_begun()
    {
        await Start();

        await Database.TakeOnCustomer("C000001");

        Assert.That(await Read(TakingOnFixtures.Batch), Is.Null);
    }

    [Test]
    public async Task The_read_in_a_picture_gives_the_batch_as_it_was_when_the_picture_was_made()
    {
        await Start();
        await Begin();

        var read = await Transactions().Picture(
            async (picture, token) =>
            {
                var before = await Reads.Read(picture, One, token);
                await End();
                return (Before: before, After: await Reads.Read(picture, One, token));
            },
            CancellationToken.None);

        Assert.That((read.Before?.Ended, read.After?.Ended), Is.EqualTo(((BatchStep?)null, (BatchStep?)null)));
        Assert.That((await Read())?.Ended, Is.Not.Null);
    }

    [TestCase("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [TestCase("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde", false)]
    [TestCase("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [TestCase("g123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [TestCase(null, false)]
    public void The_name_of_a_package_is_a_SHA_256_in_lower_case(string? text, bool isOne)
    {
        Assert.That(PackageName.TryOf(text, out var name), Is.EqualTo(isOne));
        Assert.That(name?.Value, Is.EqualTo(isOne ? text : null));
    }

    private Task Start() => InFastForwardFrom(TheDate, "NZD");

    private BatchReading Reads => new(LedgerStore.Contexts(Database.Core));

    private Task<Batch?> Read(BatchNumber? number = null) => Reads.Read(number ?? One, CancellationToken.None);

    private Task<BeginBatchOutcome> Begin(PackageName? package = null, BusinessDate? asAt = null, BatchNumber? number = null, TimeProvider? time = null) =>
        new BatchBeginning(Transactions(), Taking, time ?? Clock, BeginningLog).Begin(number ?? One, package ?? Mine, asAt ?? TheDayBefore, Load, CancellationToken.None);

    private Task<EndBatchOutcome> End(PackageName? package = null, TimeProvider? time = null) =>
        new BatchEnding(Transactions(), Taking, time ?? Clock, EndLog).End(One, package ?? Mine, Load, CancellationToken.None);
}
