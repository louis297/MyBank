using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MyBank.Platform;

/// <summary>Sets the lock time-out on a connection each time it is opened (ADR 0002 point 42, CH2 R6).</summary>
public sealed class LockTimeoutInterceptor(TimeSpan lockTimeout) : DbConnectionInterceptor
{
    private readonly string _statement =
        "SET LOCK_TIMEOUT " + ((long)lockTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = _statement;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = _statement;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Sets the time-out on a connection the caller opened itself.</summary>
    public async Task SetOn(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = _statement;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
