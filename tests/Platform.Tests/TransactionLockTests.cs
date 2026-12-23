using Microsoft.Data.SqlClient;
using MyBank.Platform.Tests.Support;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CH10 R32: an application lock that a transaction owns. Each test has a lock of its own: they run at once.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class TransactionLockTests
{
    private readonly string _name = $"test-{Guid.NewGuid():N}";
    private ModuleContexts<StoreContext> _contexts = null!;

    [SetUp]
    public async Task OpenTheStore() =>
        _contexts = new ModuleContexts<StoreContext>((await TestRun.SharedDatabase()).Channels, options => new StoreContext(options));

    [Test]
    public async Task One_transaction_holds_it_and_another_is_refused_until_the_first_has_ended()
    {
        await using var held = await Held(_name);

        Assert.That(await Taken(TimeSpan.Zero), Is.False);
        Assert.That(await Taken(TimeSpan.Zero, "another-name"), Is.True);
        await held.DisposeAsync();

        Assert.That(await Taken(TimeSpan.Zero), Is.True);
        Assert.That(await Taken(TimeSpan.Zero), Is.True, "the transaction before let it go when it committed");
    }

    [Test]
    public async Task It_is_waited_for_as_long_as_the_caller_says()
    {
        await using var held = await Held(_name);
        Assert.That(await Taken(TimeSpan.FromMilliseconds(200)), Is.False);

        var waiting = Taken(TimeSpan.FromSeconds(20));
        await Task.Delay(300);
        Assert.That(waiting.IsCompleted, Is.False);
        await held.DisposeAsync();

        Assert.That(await waiting.WaitAsync(TimeSpan.FromSeconds(10)), Is.True);
    }

    /// <summary>Whether a transaction of its own is granted the lock. It commits then.</summary>
    private async Task<bool> Taken(TimeSpan wait, string? name = null)
    {
        var outcome = await _contexts.Run((context, token) => TransactionLock.TryTake(context, name is null ? _name : $"{_name}-{name}", wait, token), CancellationToken.None);
        return ((UseCaseOutcome<bool>.Done)outcome).Value;
    }

    /// <summary>A connection whose transaction holds the lock until it is disposed.</summary>
    private async Task<SqlConnection> Held(string name)
    {
        var connection = new SqlConnection((await TestRun.SharedDatabase()).Channels);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("EXEC sp_getapplock @Resource = @name, @LockMode = N'Exclusive', @LockOwner = N'Transaction';", connection, transaction);
        command.Parameters.AddWithValue("@name", name);
        await command.ExecuteNonQueryAsync();
        return connection;
    }
}
