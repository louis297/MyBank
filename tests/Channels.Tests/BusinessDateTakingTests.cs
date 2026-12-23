using System.Diagnostics.Metrics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R31 to R34, and CH11 R16: the accepted business dates, the jump that holds the bank, and confirming a date, each on a database of its
/// own. The limit is 5 days.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class BusinessDateTakingTests : IAsyncDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ListLogger<BusinessDateTaking> _log = new();
    private readonly ListLogger<BusinessDateConfirming> _confirmLog = new();
    private TestDatabase _database = null!;
    private BusinessDateTaking _worker = null!;
    private FeedMeters _meters = null!;

    private string Store => _database.Channels;

    [SetUp]
    public async Task OpenAStoreOfItsOwn()
    {
        _database = await TestRun.FreshDatabase();
        _meters = new FeedMeters(_services.GetRequiredService<IMeterFactory>());
        _worker = NewWorker();
    }

    [TearDown]
    public async Task CloseIt() => await _database.DisposeAsync();

    public async ValueTask DisposeAsync()
    {
        _meters?.Dispose();
        await _services.DisposeAsync();
    }

    [Test]
    public async Task The_first_date_is_taken_and_each_date_after_it_within_the_limit_once()
    {
        Assert.That(await Take("2026-12-06"), Is.EqualTo("2026-12-06"));
        Assert.That(await Take("2026-12-07"), Is.EqualTo("2026-12-07"));
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Take("2026-12-07"), Is.EqualTo("2026-12-07"));
        Assert.That(await Take("2026-12-12"), Is.EqualTo("2026-12-12"));
        Assert.That(await Take("2026-12-01"), Is.EqualTo("2026-12-01"), "a date before every accepted one");

        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-01 09:31", "2026-12-06 09:30", "2026-12-07 09:30", "2026-12-12 09:31" }));
        Assert.That(await Jumps(), Is.Empty);
        Assert.That((_log.Entries, _meters.Jumps), Is.EqualTo((Array.Empty<object>(), 0L)));
    }

    [Test]
    public async Task A_jump_is_written_once_and_ends_when_another_comes_or_the_date_is_back_within_the_limit()
    {
        await Take("2026-12-08");

        Assert.That(await Take("2027-01-01"), Is.Null);
        Assert.That(await Jumps(), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:30, open" }));
        Assert.That(_meters.Jumps, Is.EqualTo(1));
        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(_log.Entries[0].Message, Does.Contain("2026-12-08").And.Contain("2027-01-01").And.Contain("5"));

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Take("2027-01-01"), Is.Null);
        Assert.That(await Jumps(), Has.Count.EqualTo(1));
        Assert.That(_meters.Jumps, Is.EqualTo(1));
        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));

        Assert.That(await Take("2027-02-01"), Is.Null);
        Assert.That(await Jumps(), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:30, ended 09:31", "2026-12-08 to 2027-02-01, seen 09:31, open" }));
        Assert.That(_meters.Jumps, Is.EqualTo(2));
        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning, LogLevel.Error }));
        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-08 09:30" }));

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Take("2026-12-09"), Is.EqualTo("2026-12-09"));
        Assert.That((await Jumps())[1], Is.EqualTo("2026-12-08 to 2027-02-01, seen 09:31, ended 09:32"));
        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-08 09:30", "2026-12-09 09:32" }));
        Assert.That(_log.Entries.Skip(3).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Information }));
        Assert.That(_meters.Jumps, Is.EqualTo(2));
    }

    /// <summary>CH11 R16: the worker that wrote the jump died before its alert, or another has started since.</summary>
    [Test]
    public async Task A_worker_that_finds_the_bank_held_tells_of_the_jump_once_and_counts_none()
    {
        await Take("2026-12-08");
        await Take("2027-01-01");
        var before = _log.Entries.Count;

        _worker = NewWorker();
        Assert.That(await Take("2027-01-01"), Is.Null);

        Assert.That(_log.Entries.Skip(before).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(_log.Entries[before].Message, Does.Contain("2026-12-08").And.Contain("2027-01-01").And.Contain("5 days"));
        Assert.That(await Take("2027-01-01"), Is.Null);
        Assert.That(_log.Entries.Skip(before).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));
        Assert.That(_meters.Jumps, Is.EqualTo(1), "that of the worker that wrote it");
        Assert.That(await Jumps(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_another_decides_a_tick_has_no_date_and_writes_nothing()
    {
        await using (await Held())
        {
            Assert.That(await Take("2026-12-06"), Is.Null);
        }

        Assert.That(await Accepted(), Is.Empty);
        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(await Take("2026-12-06"), Is.EqualTo("2026-12-06"));
    }

    [Test]
    public async Task Of_two_ticks_at_once_one_row_is_written()
    {
        await Take("2026-12-06");

        var taken = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => Take("2026-12-07"))));

        Assert.That(taken, Has.Some.EqualTo("2026-12-07").And.All.AnyOf("2026-12-07", null));
        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-06 09:30", "2026-12-07 09:30" }));
    }

    [Test]
    public async Task A_store_that_fails_gives_the_tick_no_date_and_ends_nothing_else()
    {
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        var taking = new BusinessDateTaking(Contexts(nowhere), IntakeSettings.Default, _time, _log, _services.GetRequiredService<IMeterFactory>());

        Assert.That(await taking.Take(BusinessDate.Of(2026, 12, 6), CancellationToken.None), Is.Null);

        Assert.That(_log.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error }));
    }

    // ---- R34: confirming ----

    [Test]
    public async Task The_date_that_the_bank_is_held_at_is_confirmed_once_and_then_taken()
    {
        await Take("2026-12-08");
        await Take("2027-01-01");
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await Confirm("2027-01-01"), Is.EqualTo(new ConfirmBusinessDateOutcome.Confirmed()));

        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-08 09:30", "2027-01-01 09:31 by local" }));
        Assert.That(await Jumps(), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:30, ended 09:31" }));
        Assert.That(_confirmLog.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Information }));
        Assert.That(_confirmLog.Entries[0].Message, Does.Contain("2027-01-01").And.Contain("local"));

        Assert.That(await Confirm("2027-01-01"), Is.EqualTo(new ConfirmBusinessDateOutcome.AlreadyAccepted()));
        Assert.That(await Take("2027-01-01"), Is.EqualTo("2027-01-01"));
        Assert.That(await Accepted(), Has.Count.EqualTo(2));
        Assert.That(_confirmLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_date_that_the_bank_is_not_held_at_is_not_confirmed_and_nothing_is_written()
    {
        await Take("2026-12-08");
        Assert.That(await Confirm("2026-12-08"), Is.EqualTo(new ConfirmBusinessDateOutcome.AlreadyAccepted()), "taken by itself");
        Assert.That(await Confirm("2026-12-20"), Is.EqualTo(new ConfirmBusinessDateOutcome.NotHeld(null)));

        await Take("2027-01-01");
        Assert.That(await Confirm("2027-01-10"), Is.EqualTo(new ConfirmBusinessDateOutcome.NotHeld(BusinessDate.Of(2027, 1, 1))));

        Assert.That(await Accepted(), Is.EqualTo(new[] { "2026-12-08 09:30" }));
        Assert.That(await Jumps(), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:30, open" }));
    }

    [Test]
    public async Task It_waits_for_a_tick_that_decides_and_not_for_ever()
    {
        await Take("2026-12-08");
        await Take("2027-01-01");
        await using var held = await Held();

        Assert.That(await Confirm("2027-01-01").WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(new ConfirmBusinessDateOutcome.TryAgainLater()));

        var waiting = Confirm("2027-01-01");
        await Task.Delay(300);
        Assert.That(waiting.IsCompleted, Is.False);
        await held.DisposeAsync();
        Assert.That(await waiting, Is.EqualTo(new ConfirmBusinessDateOutcome.Confirmed()));
    }

    private async Task<string?> Take(string date)
    {
        var given = BusinessDate.FromDateOnly(DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return (await _worker.Take(given, CancellationToken.None))?.ToString();
    }

    /// <summary>What a worker that starts has: it remembers no jump.</summary>
    private BusinessDateTaking NewWorker() => new(Contexts(Store), IntakeSettings.Default, _time, _log, _services.GetRequiredService<IMeterFactory>());

    private Task<ConfirmBusinessDateOutcome> Confirm(string date) => new BusinessDateConfirming(Contexts(Store), _time, _confirmLog).Confirm(date, "local", CancellationToken.None);

    private Task<IReadOnlyList<string>> Accepted() => AcceptedDates(Store);

    private Task<IReadOnlyList<string>> Jumps() => BusinessDateJumps(Store);

    /// <summary>A connection whose transaction holds the lock of R32 until it is disposed.</summary>
    private async Task<SqlConnection> Held()
    {
        var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("EXEC sp_getapplock @Resource = @name, @LockMode = N'Exclusive', @LockOwner = N'Transaction';", connection, transaction);
        command.Parameters.AddWithValue("@name", BusinessDateTaking.LockName);
        await command.ExecuteNonQueryAsync();
        return connection;
    }
}
