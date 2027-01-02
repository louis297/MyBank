using System.Net;
using Microsoft.Data.SqlClient;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CO2 R25 and R27: the store figures of the payments module's store, by its use case and by its route, each test on a fresh database.</summary>
public sealed class StoreFiguresTests : PaymentsFixture
{
    private static readonly string[] OfOneInstruction = ["Booking", "PaymentAnswer", "PaymentInstruction", "PaymentState"];

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task Every_table_of_the_schema_is_there_by_name_and_an_instruction_changes_those_that_hold_it()
    {
        var before = await new StoreFiguresReading(Contexts).Read(CancellationToken.None);
        Assert.That(before.Schema, Is.EqualTo("payments"));
        Assert.That(before.Tables.Select(table => table.Name), Is.EqualTo(await Names()));
        Assert.That(before.Tables.Select(table => table.Rows), Has.All.Zero);

        await Take(Instruction());

        var after = await new StoreFiguresReading(Contexts).Read(CancellationToken.None);
        Assert.That(after.Tables.Except(before.Tables).Select(table => (table.Name, table.Rows)), Is.EqualTo(OfOneInstruction.Select(name => (name, 1L))));
    }

    [Test]
    public async Task The_operator_route_gives_them()
    {
        await Take(Instruction());
        await using var program = await OperatorRouteProgram.Start(Store, Time, backend: null);

        var (status, body) = await program.Get("/operator/payments/store-figures");

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        var tables = (await new StoreFiguresReading(Contexts).Read(CancellationToken.None)).Tables.Select(table => $$"""{"name":"{{table.Name}}","rows":{{table.Rows}},"digest":"{{table.Digest}}"}""");
        Assert.That(body, Is.EqualTo($$"""{"schema":"payments","tables":[{{string.Join(',', tables)}}]}"""));
        Assert.That(body, Does.Not.Contain("Harbour").And.Not.Contain("0987654"), "no content of a row");
    }

    private async Task<IReadOnlyList<string>> Names()
    {
        await using var connection = new SqlConnection(Store);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT name FROM sys.tables WHERE schema_id = SCHEMA_ID(N'payments')", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return [.. names.Order(StringComparer.Ordinal)];
    }
}
