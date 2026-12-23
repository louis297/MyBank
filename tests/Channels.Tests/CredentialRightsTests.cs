using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Channels.Store;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH7 R6, R9, R23 and R24: what the database keeps of a credential, whatever the code does. Each test writes its rows as
/// the module login, for corporate customers of its own.
/// </summary>
public class CredentialRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int UniqueConstraintBroken = 2627;
    private const int UniqueIndexBroken = 2601;

    [Test]
    public async Task A_credential_is_read_back_as_it_was_written()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var written = Credential(await MadeCustomer(store), slot: 2);

        Assert.That(await ErrorOf(store, written), Is.Null);

        var read = (await Read(store, written.CredentialId))!;
        Assert.That(read.SecretHash, Is.EqualTo(written.SecretHash).And.Length.EqualTo(32));
        Assert.That(
            (read.CorporateCustomerId, read.Slot, read.RequestId, read.IssuedAt, read.IssuedBy, read.WithdrawnAt, read.WithdrawnBy),
            Is.EqualTo((written.CorporateCustomerId, (byte)2, written.RequestId, Now, "ana", (DateTimeOffset?)null, (string?)null)));
    }

    [Test]
    public async Task The_module_login_withdraws_a_credential_and_never_removes_one()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var credential = Credential(await MadeCustomer(store));
        Assert.That(await ErrorOf(store, credential), Is.Null);

        Assert.That(await ErrorOf(store, $"UPDATE channels.Credential SET WithdrawnAt = '2026-12-22T10:00:00+00:00' WHERE CredentialId = N'{credential.CredentialId}'"), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Withdrawal(credential)), Is.Null);
        Assert.That(await ErrorOf(store, $"DELETE FROM channels.Credential WHERE CredentialId = N'{credential.CredentialId}'"), Is.EqualTo(PermissionDenied));
        Assert.That((await Read(store, credential.CredentialId))?.WithdrawnBy, Is.EqualTo("ben"));
    }

    [Test]
    public async Task A_third_slot_and_a_corporate_customer_that_is_not_there_are_refused()
    {
        var store = (await TestRun.SharedDatabase()).Channels;

        Assert.That(await ErrorOf(store, Credential(await MadeCustomer(store), slot: 3)), Is.EqualTo(ConstraintBroken));
        Assert.That(await ErrorOf(store, Credential("nobody-" + RandomNumberGenerator.GetHexString(16, lowercase: true))), Is.EqualTo(ConstraintBroken));
    }

    [Test]
    public async Task A_corporate_customer_has_two_live_credentials_at_most_and_a_withdrawn_one_frees_its_slot()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var customer = await MadeCustomer(store);
        var first = Credential(customer, slot: 1);
        Assert.That(await ErrorOf(store, first), Is.Null);
        Assert.That(await ErrorOf(store, Credential(customer, slot: 2)), Is.Null);

        Assert.That(await ErrorOf(store, Credential(customer, slot: 1)), Is.EqualTo(UniqueIndexBroken));
        Assert.That(await ErrorOf(store, Credential(customer, slot: 2)), Is.EqualTo(UniqueIndexBroken));

        Assert.That(await ErrorOf(store, Withdrawal(first)), Is.Null);
        Assert.That(await ErrorOf(store, Credential(customer, slot: 1)), Is.Null);
    }

    [Test]
    public async Task One_request_id_issues_one_credential()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var first = Credential(await MadeCustomer(store));
        Assert.That(await ErrorOf(store, first), Is.Null);
        var second = Credential(await MadeCustomer(store));
        second.RequestId = first.RequestId;

        Assert.That(await ErrorOf(store, second), Is.EqualTo(UniqueConstraintBroken));
    }

    private static CredentialRecord Credential(string customer, byte slot = 1) => new()
    {
        CredentialId = RandomNumberGenerator.GetHexString(32, lowercase: true),
        CorporateCustomerId = customer,
        Slot = slot,
        SecretHash = RandomNumberGenerator.GetBytes(32),
        RequestId = "r-" + RandomNumberGenerator.GetHexString(16, lowercase: true),
        IssuedAt = Now,
        IssuedBy = "ana",
    };

    private static string Withdrawal(CredentialRecord credential) =>
        $"UPDATE channels.Credential SET WithdrawnAt = '2026-12-22T10:00:00+00:00', WithdrawnBy = N'ben' WHERE CredentialId = N'{credential.CredentialId}'";

    private static async Task<CredentialRecord?> Read(string connectionString, string id)
    {
        await using var context = Contexts(connectionString).Create();
        return await context.Credentials.AsNoTracking().SingleOrDefaultAsync(row => row.CredentialId == id);
    }

    /// <summary>The number of the error that SQL Server gives when the row is inserted, or null when it takes it.</summary>
    private static async Task<int?> ErrorOf(string connectionString, CredentialRecord credential)
    {
        await using var context = Contexts(connectionString).Create();
        context.Credentials.Add(credential);
        try
        {
            await context.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException refused)
        {
            return refused.Number;
        }
    }

    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    private static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }
}
