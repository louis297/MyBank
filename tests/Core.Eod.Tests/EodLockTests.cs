using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R16: the EOD lock, which keeps two ticks from working at once.</summary>
public sealed class EodLockTests : EodFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);

    [Test]
    public async Task While_one_tick_works_another_leaves_and_changes_nothing()
    {
        await InFastForward("NZD");
        await Request(First);
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);
        var working = Tick(posting);
        await posting.Waits.Came;

        await Tick(posting);

        Assert.That(posting.Runs, Is.EqualTo(new[] { First }));
        await IsClosing(First);
        Assert.That(EodLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Debug, "Another EOD is at work. This tick does nothing."),
        }));

        posting.Waits.GoOn();
        await working;
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(posting.Runs, Is.EqualTo(new[] { First }));
        Assert.That(Meter.Closed, Is.EqualTo(1));
    }

    [Test]
    public async Task It_is_owned_by_a_session_and_holds_up_no_change_of_the_core()
    {
        await InFastForward("NZD");
        await Request(First);
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);
        var working = Tick(posting);
        await posting.Waits.Came;

        Assert.That(await Owners(EodTick.LockName), Is.EqualTo(new[] { ("SESSION", "GRANT", "X") }));
        Assert.That(await Owners(BusinessDateLock.Name), Is.Empty, "no step holds it between two pages");
        var taken = await Transactions(Short).Run((transaction, token) => ClosingDateTaking.Take(transaction, First, token), CancellationToken.None);
        Assert.That(taken, Is.EqualTo(new UseCaseOutcome<TakeClosingDateOutcome>.Done(new TakeClosingDateOutcome.Taken(First, First))));

        posting.Waits.GoOn();
        await working;
        Assert.That(await Owners(EodTick.LockName), Is.Empty);
    }

    [Test]
    public async Task A_tick_that_ended_lets_it_go_also_when_a_step_failed()
    {
        await InFastForward();
        await Request(First);
        var failing = new FailingStep();
        await Tick(failing);
        failing.Passes = true;

        await Tick(failing);

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task A_worker_that_died_holds_it_no_longer()
    {
        await InFastForward();
        await Request(First);
        await using (var died = new SqlConnection(new SqlConnectionStringBuilder(Database.Core) { Pooling = false }.ConnectionString))
        {
            await died.OpenAsync();
            Assert.That(await SessionLock.TryTake(died, "MyBank.Core.Eod", CancellationToken.None), Is.Not.Null);
            await Tick();
            Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)), "while it lives nobody else works");
        }

        // SQL Server ends the session a moment after the connection is closed.
        for (var waited = 0; (await Owners(EodTick.LockName)).Count > 0 && waited < 1500; waited++)
        {
            await Task.Delay(20);
        }

        await Tick();
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    private Task Tick(params IEodStep[] steps) => Eod(null, steps).Run(CancellationToken.None, CancellationToken.None);

    /// <summary>
    /// Who holds the lock or waits for it: the owner, the status and the mode. SQL Server counts a session that reads its view of the locks as a user
    /// of every database, so it kills the session when another test drops its database at that moment. The view is then read again.
    /// </summary>
    private async Task<IReadOnlyList<(string Owner, string Status, string Mode)>> Owners(string name)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await OwnersNow(name);
            }
            catch (SqlException killed) when (killed.Class >= 20 && attempt < 10)
            {
                await Task.Delay(20);
            }
        }
    }

    private async Task<IReadOnlyList<(string Owner, string Status, string Mode)>> OwnersNow(string name)
    {
        await using var connection = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT request_owner_type, request_status, request_mode FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND resource_database_id = DB_ID(@database) " +
            "AND resource_description LIKE '%[[]' + @name + ']%'",
            connection);
        command.Parameters.AddWithValue("@database", Database.Name);
        command.Parameters.AddWithValue("@name", name);
        await using var reader = await command.ExecuteReaderAsync();
        var owners = new List<(string, string, string)>();
        while (await reader.ReadAsync())
        {
            owners.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        }

        return owners;
    }
}
