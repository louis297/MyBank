using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Payments.Tests.Support;

/// <summary>What the store holds of one instruction.</summary>
public sealed record Kept(
    PaymentInstructionRecord Record, IReadOnlyList<BookingRecord> Bookings, IReadOnlyList<PaymentAnswerRecord> Answers, IReadOnlyList<PaymentStateRecord> States,
    IReadOnlyList<ReturnDebitRecord> ReturnDebits)
{
    /// <summary>Whether it is a return instruction (CH6 R13).</summary>
    public bool IsReturn => Record.ReturnOf is not null;
}

/// <summary>
/// What every test of the use cases has: the payments module over the shared database, with a clock the test controls
/// and a log it reads, and corporate customers of its own. When a test ends, the invariants hold for each of them.
/// </summary>
public abstract class PaymentsFixture
{
    protected static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 30, 0, TimeSpan.Zero);

    private readonly List<string> _customers = [];
    private readonly LoggerFactory _loggers = new();
    private TestDatabase? _database;

    protected PaymentsFixture()
    {
        _loggers.AddProvider(Log);
        Customer = NewCustomer();
    }

    protected ListLoggerProvider Log { get; } = new();

    /// <summary>The backend. It books when a test says nothing.</summary>
    protected CannedBookingBackend Backend { get; } = new();

    /// <summary>The booking gate (CO2 R17). It is open when a test says nothing.</summary>
    protected GateOfTest Gate { get; } = new();

    protected AnsweredMeter Meter { get; } = new();

    protected FakeTimeProvider Time { get; } = new(Now);

    /// <summary>The module connection string of Payments.</summary>
    protected string Store { get; private set; } = string.Empty;

    /// <summary>The database of the test.</summary>
    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test has no database yet.");

    protected ModuleContexts<PaymentsDbContext> Contexts => PaymentsStore.Contexts(Store);

    /// <summary>The customer: a corporate customer of the test's own.</summary>
    protected string Customer { get; }

    /// <summary>Whether each test has a database to itself: one that reads every instruction of the store does.</summary>
    protected virtual bool OnAFreshDatabase => false;

    [SetUp]
    public async Task OpenTheStore()
    {
        _database = OnAFreshDatabase ? await TestRun.FreshDatabase() : await TestRun.SharedDatabase();
        Store = _database.Payments;
    }

    protected ILogger<T> Logger<T>() => _loggers.CreateLogger<T>();

    protected InstructionTaking Taking() => Taking(Backend);

    protected InstructionTaking Taking(IBackendBooking? backend) => new(
        Contexts,
        new Answering(Contexts, backend, Time, Meter.Factory, _loggers.CreateLogger<Answering>()),
        Gate,
        Time,
        _loggers.CreateLogger<InstructionTaking>());

    protected Task<TakingOutcome> Take(PaymentInstruction instruction) => Taking().Take(instruction, CancellationToken.None);

    /// <summary>A corporate customer that no other test uses, whose instructions are held to the invariants.</summary>
    protected string NewCustomer()
    {
        var customer = "c-" + RandomNumberGenerator.GetHexString(16, lowercase: true);
        _customers.Add(customer);
        return customer;
    }

    /// <summary>The instruction: 600.00 NZD to Harbour Supplies Ltd, under an instruction id drawn for the test.</summary>
    protected PaymentInstruction Instruction() => new(
        Customer,
        "pay-" + RandomNumberGenerator.GetHexString(16, lowercase: true),
        Account(),
        Nzd(600m),
        new Payee("Harbour Supplies Ltd", "06-0501-0987654-001"),
        "Order 88");

    protected static AccountNumber Account() => AccountNumber.Of(string.Create(
        CultureInfo.InvariantCulture,
        $"96-{RandomNumberGenerator.GetInt32(10000):D4}-{RandomNumberGenerator.GetInt32(10000000):D7}-{RandomNumberGenerator.GetInt32(1000):D3}"));

    protected static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));

    /// <summary>What the store holds for a corporate customer, in the order of the instruction ids.</summary>
    protected async Task<IReadOnlyList<Kept>> InStore(string? customer = null)
    {
        var whose = customer ?? Customer;
        await using var context = Contexts.Create();
        var records = await context.Instructions.AsNoTracking().Where(row => row.CorporateCustomerId == whose).OrderBy(row => row.InstructionId).ToListAsync();
        var ids = records.Select(row => row.PaymentId).ToList();
        var bookings = await context.Bookings.AsNoTracking().Where(row => ids.Contains(row.PaymentId!)).ToListAsync();
        var answers = await context.Answers.AsNoTracking().Where(row => ids.Contains(row.PaymentId)).ToListAsync();
        var states = await context.States.AsNoTracking().Where(row => ids.Contains(row.PaymentId)).ToListAsync();
        var references = bookings.Select(row => row.BookingReference).ToList();
        var debits = await context.ReturnDebits.AsNoTracking().Where(row => references.Contains(row.BookingReference)).ToListAsync();
        return
        [
            .. records.Select(record => new Kept(
                record,
                [.. bookings.Where(row => row.PaymentId == record.PaymentId)],
                [.. answers.Where(row => row.PaymentId == record.PaymentId)],
                [.. states.Where(row => row.PaymentId == record.PaymentId)],
                [.. debits.Where(debit => bookings.Any(row => row.PaymentId == record.PaymentId && row.BookingReference == debit.BookingReference))])),
        ];
    }

    /// <summary>What the store holds of the one instruction of a corporate customer.</summary>
    protected async Task<Kept> TheOne(string? customer = null)
    {
        var kept = await InStore(customer);
        Assert.That(kept, Has.Count.EqualTo(1), "the store holds one instruction of the corporate customer");
        return kept[0];
    }

    /// <summary>Writes the answer of an instruction, and its state, as the module login.</summary>
    protected async Task WriteAnswer(string paymentId, string answer, string? reason)
    {
        await using var context = Contexts.Create();
        context.Answers.Add(new PaymentAnswerRecord { PaymentId = paymentId, Answer = answer, RejectionReason = reason, AnsweredAt = Now, AnsweredBy = "request" });
        (await context.States.SingleAsync(row => row.PaymentId == paymentId)).State = answer;
        await context.SaveChangesAsync();
    }

    /// <summary>Runs a statement on the test's database as its owner: one that the module login may not run.</summary>
    protected async Task AsOwner(string statement)
    {
        await using var connection = new SqlConnection(_database!.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Ends, as the server's administrator, the session that holds a lock on the test's database.</summary>
    protected async Task EndTheSessionThatHolds(string lockName)
    {
        var session = await LockView.Read(async view =>
        {
            await using var find = new SqlCommand(
                "SELECT request_session_id FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND resource_database_id = DB_ID(@database) AND resource_description LIKE '%' + @name + '%'",
                view);
            find.Parameters.AddWithValue("@database", _database!.Name);
            find.Parameters.AddWithValue("@name", lockName[..Math.Min(32, lockName.Length)]);
            return await find.ExecuteScalarAsync();
        });
        Assert.That(session, Is.Not.Null, "a session holds the lock");
        await using var connection = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await connection.OpenAsync();
        await using var kill = new SqlCommand($"KILL {session}", connection);
        await kill.ExecuteNonQueryAsync();
    }

    /// <summary>No log entry holds a payee's name, a payee's account or a reference (R25).</summary>
    protected void AssertNoPayeeIsLogged() => Assert.That(
        Log.Entries.Select(entry => entry.Message),
        Has.None.Contains("Harbour").And.None.Contains("Order 88").And.None.Contains("0987654"));

    /// <summary>
    /// The invariants (CH4, test list of R20 to R22; CH6, that of R16 to R18): one state for each record, one debit for each
    /// payment instruction, and one credit at most; the return debit of a return instruction is where its state says; received exactly when
    /// there is no answer, and otherwise the answer's word, or a state that follows accepted (CH5 R13); no payment id and
    /// no booking reference twice.
    /// </summary>
    [TearDown]
    public async Task TheInvariantsHold()
    {
        await using var database = _database;
        var kept = new List<Kept>();
        foreach (var customer in _customers)
        {
            kept.AddRange(await InStore(customer));
        }

        foreach (var instruction in kept)
        {
            Assert.That(instruction.States, Has.Count.EqualTo(1), "one state");
            if (instruction.IsReturn)
            {
                AssertTheReturnDebitFits(instruction);
            }
            else
            {
                Assert.That(instruction.Bookings.Count(row => row.Direction == "debit"), Is.EqualTo(1), "one debit");
                Assert.That(instruction.ReturnDebits, Is.Empty, "the debit of a payment instruction sends nothing back");
            }

            Assert.That(instruction.Bookings.Count(row => row.Direction == "credit"), Is.LessThanOrEqualTo(1), "one credit at most, which sends the payment back (CH5 R12)");
            Assert.That(instruction.Answers, Has.Count.LessThanOrEqualTo(1), "one answer at most");
            Assert.That(
                instruction.States[0].State is "sent" or "returned" ? "accepted" : instruction.States[0].State,
                Is.EqualTo(instruction.Answers.SingleOrDefault()?.Answer ?? "received"),
                "the state is the answer's word, or follows accepted");
        }

        Assert.That(kept.Select(instruction => instruction.Record.PaymentId), Is.Unique);
        Assert.That(kept.SelectMany(instruction => instruction.Bookings).Select(row => row.BookingReference), Is.Unique);
        _loggers.Dispose();
        Meter.Dispose();
    }

    /// <summary>
    /// A return instruction that is received has a return debit that is asking; one that is accepted or sent has one that is
    /// booked; one that is rejected has one that is refused, or no booking at all; and none is returned.
    /// </summary>
    private static void AssertTheReturnDebitFits(Kept instruction)
    {
        var state = instruction.States[0].State;
        var expected = state switch
        {
            "received" => "asking",
            "accepted" or "sent" => "booked",
            "rejected" => instruction.Bookings.Count == 0 ? null : "refused",
            _ => throw new AssertionException($"A return instruction is never {state}."),
        };
        Assert.That(instruction.Bookings.Select(row => row.Direction), Is.EqualTo(expected is null ? [] : new[] { "debit" }), "the bookings of a return instruction");
        Assert.That(instruction.ReturnDebits.Select(row => row.State), Is.EqualTo(expected is null ? [] : new[] { expected }), $"the return debit of one that is {state}");
    }
}
