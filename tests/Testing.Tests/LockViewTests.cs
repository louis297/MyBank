using Microsoft.Data.SqlClient;

namespace MyBank.Testing.Tests;

/// <summary>The view of the locks, read while other tests drop their databases.</summary>
public sealed class LockViewTests
{
    /// <summary>What a drop of another test's database does to a session that reads the view at that moment.</summary>
    [Test]
    public async Task A_read_whose_session_is_killed_is_made_again()
    {
        var reads = 0;
        var read = 0;

        await Assert.ThatAsync(
            async () => read = await LockView.Read(async connection =>
            {
                if (++reads > 1)
                {
                    return await Locks(connection);
                }

                // The statement is under way when the session is killed. SqlClient itself opens one again that was killed between two statements.
                var reading = Scalar(connection, "WAITFOR DELAY '00:00:30'; SELECT 1");
                await KillOnceItWaits(connection.ServerProcessId);
                return await reading;
            }),
            Throws.Nothing);

        Assert.That((reads, read), Is.EqualTo((2, 0)));
    }

    [Test]
    public async Task Any_other_failure_reaches_the_test_at_once()
    {
        var reads = 0;

        await Assert.ThatAsync(
            () => LockView.Read(connection =>
            {
                reads++;
                return Scalar(connection, "SELECT 1 / 0");
            }),
            Throws.InstanceOf<SqlException>());

        Assert.That(reads, Is.EqualTo(1));
    }

    [Test]
    public async Task It_is_read_in_the_database_that_the_test_names()
    {
        var database = await TestRun.SharedDatabase();

        Assert.That(await LockView.Read(connection => Scalar(connection, "SELECT DB_ID()"), database), Is.EqualTo(await LockView.Read(connection => Scalar(connection, $"SELECT DB_ID('{database.Name}')"))));
    }

    private static Task<int> Locks(SqlConnection connection) => Scalar(connection, "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND resource_description LIKE '%nobody holds this%'");

    private static async Task KillOnceItWaits(int session)
    {
        await using var other = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await other.OpenAsync();
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (await Scalar(other, $"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE session_id = {session} AND wait_type = 'WAITFOR'") == 0)
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(until), "the statement never waited");
            await Task.Delay(20);
        }

        await using var kill = new SqlCommand($"KILL {session}", other);
        await kill.ExecuteNonQueryAsync();
    }

    private static async Task<int> Scalar(SqlConnection connection, string statement)
    {
        await using var command = new SqlCommand(statement, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
