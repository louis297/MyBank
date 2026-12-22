using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>Payment instructions of a test database, written and read as the owner login.</summary>
internal static class Payments
{
    /// <summary>An instruction for 600.00 NZD that was received long ago and has no answer.</summary>
    public static async Task Received(TestDatabase database, string paymentId, string number)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "INSERT INTO payments.PaymentInstruction (PaymentId, CorporateCustomerId, InstructionId, AccountNumber, Amount, Currency, PayeeName, PayeeAccount, Reference, ReceivedAt) " +
            "VALUES (@id, N'harbour-traders', N'pay-1', @number, 600.00, 'NZD', N'Harbour Supplies Ltd', N'06-0501-0987654-001', N'Order 88', '2026-12-01T00:00:00+00:00'); " +
            "INSERT INTO payments.Booking (BookingReference, PaymentId, Direction, RecordedAt) VALUES (N'MB-' + @id, @id, N'debit', '2026-12-01T00:00:00+00:00'); " +
            "INSERT INTO payments.PaymentState (PaymentId, State, Since) VALUES (@id, N'received', '2026-12-01T00:00:00+00:00');",
            connection);
        command.Parameters.AddWithValue("@id", paymentId);
        command.Parameters.AddWithValue("@number", number);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The payment ids of the store.</summary>
    public static async Task<IReadOnlyList<string>> Ids(TestDatabase database)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT PaymentId FROM payments.PaymentInstruction", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var ids = new List<string>();
        while (await reader.ReadAsync())
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }

    /// <summary>The answer of an instruction and who wrote it, once there is one, or "no answer" after 30 seconds.</summary>
    public static async Task<string> StateOnceAnswered(TestDatabase database, string paymentId)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        for (var n = 0; n < 150; n++)
        {
            await using var command = new SqlCommand("SELECT Answer + N' by ' + AnsweredBy FROM payments.PaymentAnswer WHERE PaymentId = @id", connection);
            command.Parameters.AddWithValue("@id", paymentId);
            if (await command.ExecuteScalarAsync() is string answer)
            {
                return answer;
            }

            await Task.Delay(200);
        }

        return "no answer";
    }
}
