using System.Globalization;
using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>The balance rows of a test database, which a test puts wrong and right again as the owner login.</summary>
internal static class Books
{
    /// <summary>Writes the kept balance of an account past the bank's code.</summary>
    public static async Task WriteKeptBalance(TestDatabase database, string accountNumber, string amount)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE core.AccountBalance SET KeptBalance = @amount WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = @number)", connection);
        command.Parameters.AddWithValue("@amount", decimal.Parse(amount, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@number", accountNumber);
        Assert.That(await command.ExecuteNonQueryAsync(), Is.EqualTo(1), accountNumber);
    }
}
