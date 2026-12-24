using System.Globalization;
using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// The check of the history of the business date (CL1 R31), written once. A test runs it on a database after its own assertions.
/// </summary>
public static class BusinessDateHistory
{
    /// <summary>
    /// What is wrong with the history, each as one line that names a date, or nothing. It is whole when its dates run from the
    /// first business date with no gap; when every date before the latest was opened, was closing and was closed, and the latest
    /// was opened and not closed; and when each date was closed at the instant at which the next was opened.
    /// </summary>
    /// <remarks>It reads the tables itself and not through the ledger, whose code it checks.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var readFirst = new SqlCommand("SELECT BusinessDate FROM core.FirstBusinessDate", connection);
        var first = await readFirst.ExecuteScalarAsync() is DateTime date ? DateOnly.FromDateTime(date) : (DateOnly?)null;
        var history = await Read(connection);

        if (first is null || history.Count == 0)
        {
            return (first, history.Count) switch
            {
                (null, 0) => [],
                (null, _) => [$"The history begins with {Text(history[0].Date)}, and there is no first business date."],
                _ => [$"The first business date is {Text(first.Value)}, and the history is empty."],
            };
        }

        var problems = new List<string>();
        if (history[0].Date != first)
        {
            problems.Add($"The history begins with {Text(history[0].Date)}, and the first business date is {Text(first.Value)}.");
        }

        for (var at = 0; at < history.Count; at++)
        {
            var (day, rows) = history[at];
            var next = at + 1 < history.Count ? history[at + 1] : ((DateOnly Date, Dictionary<string, DateTimeOffset> Rows)?)null;
            foreach (var state in next is null ? ["open"] : new[] { "open", "closing", "closed" })
            {
                if (!rows.ContainsKey(state))
                {
                    problems.Add($"{Text(day)} has no row {state}.");
                }
            }

            if (next is null)
            {
                if (rows.ContainsKey("closed"))
                {
                    problems.Add($"{Text(day)} is closed, and it is the latest date.");
                }
            }
            else if (next.Value.Date != day.AddDays(1))
            {
                problems.Add($"{Text(next.Value.Date)} follows {Text(day)}: the dates between them are missing.");
            }
            else if (rows.TryGetValue("closed", out var closed) && next.Value.Rows.TryGetValue("open", out var opened) && closed != opened)
            {
                problems.Add($"{Text(day)} was closed at {closed:O}, and {Text(next.Value.Date)} was opened at {opened:O}.");
            }
        }

        return problems;
    }

    private static async Task<List<(DateOnly Date, Dictionary<string, DateTimeOffset> Rows)>> Read(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT BusinessDate, State, ChangedAt FROM core.BusinessDateChange ORDER BY BusinessDate", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var history = new List<(DateOnly Date, Dictionary<string, DateTimeOffset> Rows)>();
        while (await reader.ReadAsync())
        {
            var date = DateOnly.FromDateTime(reader.GetDateTime(0));
            if (history.Count == 0 || history[^1].Date != date)
            {
                history.Add((date, new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal)));
            }

            history[^1].Rows.Add(reader.GetString(1), reader.GetDateTimeOffset(2));
        }

        return history;
    }

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
