using System.Globalization;
using System.Text.Json;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;
using MyBank.TestSupport.Fineract;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>
/// CH4 R51: the adapter books in a real Fineract. The checks write small amounts to one corporate account, under booking
/// references of their own, and leave its balance as it was. Each is skipped without the three variables. They run one at
/// a time, after every check that only reads: afterwards the legacy bank is not the baseline.
/// </summary>
[NonParallelizable]
public sealed class LegacyBankChecksThatWrite
{
    private const string Number = "99-0001-0000002-000";

    /// <summary>An ordinary account, whose id is 8 in every legacy bank.</summary>
    private const string OtherNumber = "99-0001-0000045-000";

    private const string Transactions = "/savingsaccounts/external-id/" + Number + "/transactions";

    private static readonly string[] Refused = ["userMessageGlobalisationCode", "errors[].userMessageGlobalisationCode"];

    private static readonly string[] Looked = ["transactionType.code", "amount", "currency.code"];

    private readonly List<string> _lines = [];

    [Test]
    public async Task A_credit_and_a_debit_are_booked_once_each_and_read_back_with_their_references()
    {
        using var bank = LegacyBank.OpenToWrite();
        using var backend = Backend(bank);
        var balance = await bank.Balance(Number);
        var before = await JournalEntries(bank);
        var credit = Booking(Direction.Credit, 1m);
        var debit = Booking(Direction.Debit, 1m);

        foreach (var booking in new[] { credit, debit, credit, debit })
        {
            Assert.That(await backend.Book(booking, CancellationToken.None), Is.EqualTo(new BookingAnswer.Booked()));
        }

        Assert.That(await JournalEntries(bank), Is.EqualTo(before + 2));
        var date = await bank.BusinessDate();
        foreach (var (booking, type) in new[] { (credit, "deposit"), (debit, "withdrawal") })
        {
            var (status, transaction) = await bank.Send(Look(Number, booking.Reference));
            Assert.That(status, Is.EqualTo(200));
            Assert.That(transaction.GetProperty("transactionType").GetProperty("code").GetString(), Is.EqualTo("savingsAccountTransactionType." + type));
            Assert.That(transaction.GetProperty("amount").GetDecimal(), Is.EqualTo(1m));
            Assert.That(transaction.GetProperty("date").EnumerateArray().Select(part => part.GetInt32()), Is.EqualTo(new[] { date.Year, date.Month, date.Day }));
        }

        var (movements, last) = await ReadToTheEnd(backend);
        Assert.That(
            movements.Where(movement => movement.BookingReference == credit.Reference || movement.BookingReference == debit.Reference)
                .Select(movement => (movement.BookingReference, movement.Direction, movement.Amount)),
            Is.EqualTo(new[] { (credit.Reference, Direction.Credit, credit.Amount), (debit.Reference, Direction.Debit, debit.Amount) }));
        Assert.That(last!.Amount, Is.EqualTo(balance));
        Assert.That(_lines, Is.Empty);

        // The generator's own transactions have an external id each, and none of them is a booking reference.
        var ofTheGenerator = (await bank.Send("/savingsaccounts/1/transactions/1")).Body;
        Assert.That(ofTheGenerator.GetProperty("externalId").GetString(), Does.StartWith("GEN-"));
        Assert.That(movements.Single(movement => movement.Source.Id == "S1").BookingReference, Is.Null);
        Assert.That(movements.Take((int)Generated).Select(movement => movement.BookingReference), Is.All.Null);
    }

    [Test]
    public async Task A_debit_past_the_balance_is_refused_and_nothing_has_its_reference()
    {
        using var bank = LegacyBank.OpenToWrite();
        using var backend = Backend(bank);
        var balance = await bank.Balance(Number);
        var booking = Booking(Direction.Debit, balance + 1m);

        var answer = await backend.Book(booking, CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new BookingAnswer.Refused(RefusalReason.InsufficientFunds)));
        Assert.That((await bank.Send(Look(Number, booking.Reference))).Status, Is.EqualTo(404));
        Assert.That(await bank.Balance(Number), Is.EqualTo(balance));
        Assert.That(_lines, Is.Empty);
    }

    [Test]
    public async Task Fineract_answers_a_booking_in_the_shapes_of_the_canned_responses()
    {
        using var bank = LegacyBank.OpenToWrite();
        var balance = await bank.Balance(Number);
        var (types, type) = await MoneyTransfer(bank);
        Shape.AssertIs(types, Canned.PaymentTypes, "[].id", "[].name");
        var (withdrawn, undone) = (NewReference(), NewReference());

        // Of the answer to a write the adapter reads nothing but that it is JSON.
        var booked = await Write(bank, type, "withdrawal", 1m, withdrawn);
        Assert.That((booked.Status, booked.Body.ValueKind), Is.EqualTo((200, JsonValueKind.Object)));
        booked = await Write(bank, type, "deposit", 1m, NewReference());
        Assert.That((booked.Status, booked.Body.ValueKind), Is.EqualTo((200, JsonValueKind.Object)));

        await AssertRefusal(Write(bank, type, "withdrawal", balance + 1m, NewReference()), 403, Canned.LackOfMoney, Refused);
        await AssertRefusal(Write(bank, type, "withdrawal", 1m, withdrawn), 403, Canned.ExternalIdInUse, Refused);
        await AssertRefusal(bank.Send(Look(Number, NewReference())), 404, Canned.NoSuchReference, Refused);
        await AssertRefusal(
            bank.Send(Look(OtherNumber, withdrawn)),
            404,
            $"bookings/savingsaccounts_external-id_{OtherNumber}_transactions_external-id_{Canned.WithdrawnReference}.404",
            Refused);

        var (status, transaction) = await bank.Send(Look(Number, withdrawn));
        Assert.That(status, Is.EqualTo(200));
        Shape.AssertIs(transaction, Canned.Withdrawn, Looked);

        Assert.That((await Write(bank, type, "deposit", 1m, undone)).Status, Is.EqualTo(200));
        Assert.That((await bank.Post(Look(Number, undone) + "?command=undo", "{}")).Status, Is.EqualTo(200));
        (status, transaction) = await bank.Send(Look(Number, undone));
        Assert.That((status, transaction.GetProperty("reversed").GetBoolean()), Is.EqualTo((200, true)));
        Shape.AssertIs(transaction, Canned.Undone, Looked);

        var id = (await bank.Send(Look(Number, withdrawn))).Body.GetProperty("id").GetInt64();
        Shape.AssertIs((await bank.Send($"/savingsaccounts/1/transactions/{id}")).Body, "bookings/savingsaccounts_1_transactions_1989", "id", "externalId");
        Shape.AssertIs((await bank.Send("/savingsaccounts/1/transactions/1")).Body, "baseline/savingsaccounts_1_transactions_1", "id", "externalId");
        Shape.AssertIs((await bank.Send("/savingsaccounts/8/transactions/1279")).Body, "baseline/savingsaccounts_8_transactions_1279", "id", "externalId");

        await AssertAConflict(bank, type);
        Assert.That(await bank.Balance(Number), Is.EqualTo(balance));
    }

    /// <summary>How many of the account's movements the generator made: the baseline has them before any booking of the bank.</summary>
    private const long Generated = 65;

    /// <summary>
    /// Deposits at one moment, of which Fineract refuses some (LG6 R10), as often as it takes to see one refused. What was
    /// booked is withdrawn again.
    /// </summary>
    private static async Task AssertAConflict(LegacyBank bank, long type)
    {
        (int Status, JsonElement Body)? conflict = null;
        for (var n = 0; n < 5 && conflict is null; n++)
        {
            var answers = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Write(bank, type, "deposit", 1m, NewReference())));
            var booked = answers.Count(answer => answer.Status == 200);
            if (booked > 0)
            {
                Assert.That((await Write(bank, type, "withdrawal", booked, NewReference())).Status, Is.EqualTo(200));
            }

            conflict = answers.Where(answer => answer.Status != 200).Select(answer => ((int, JsonElement)?)answer).FirstOrDefault();
        }

        Assert.That(conflict, Is.Not.Null, "Fineract refused none of five times 16 writes at one moment");
        await AssertRefusal(Task.FromResult(conflict!.Value), 409, Canned.Conflict, ["userMessageGlobalisationCode"]);
    }

    /// <summary>The refusal has the status, the shape and the code of the canned one.</summary>
    private static async Task AssertRefusal(Task<(int Status, JsonElement Body)> sent, int status, string canned, string[] members)
    {
        var (answered, body) = await sent;
        Assert.That(answered, Is.EqualTo(status), canned);
        Shape.AssertIs(body, canned, members);
        Assert.That(
            body.GetProperty("userMessageGlobalisationCode").GetString(),
            Is.EqualTo(Canned.Element(Canned.Text(canned)).GetProperty("userMessageGlobalisationCode").GetString()));
    }

    private static async Task<(JsonElement Body, long Id)> MoneyTransfer(LegacyBank bank)
    {
        var (status, body) = await bank.Send("/paymenttypes");
        Assert.That(status, Is.EqualTo(200));
        return (body, body.EnumerateArray().Single(type => type.GetProperty("name").GetString() == "Money Transfer").GetProperty("id").GetInt64());
    }

    /// <summary>One write of the check's own, with the body of CH4 R38.</summary>
    private static async Task<(int Status, JsonElement Body)> Write(LegacyBank bank, long type, string command, decimal amount, BookingReference reference) =>
        await bank.Post(
            $"{Transactions}?command={command}",
            JsonSerializer.Serialize(new
            {
                transactionDate = (await bank.BusinessDate()).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                transactionAmount = amount,
                paymentTypeId = type,
                externalId = reference.Text,
                dateFormat = "yyyy-MM-dd",
                locale = "en",
            }));

    /// <summary>How many journal entries the account has on the control account of its product.</summary>
    private static async Task<int> JournalEntries(LegacyBank bank) =>
        (await bank.Send("/journalentries?savingsId=1&glAccountId=3&offset=0&limit=1")).Body.GetProperty("totalFilteredRecords").GetInt32();

    private static async Task<(IReadOnlyList<Movement> Movements, Money? Balance)> ReadToTheEnd(FineractBackend backend)
    {
        var movements = new List<Movement>();
        IntakePosition? after = null;
        while (true)
        {
            var answer = await backend.ActivityAfter(AccountNumber.Of(Number), after, CancellationToken.None);
            Assert.That(answer, Is.InstanceOf<ActivityAnswer.Found>(), answer.ToString());
            var page = ((ActivityAnswer.Found)answer).Page;
            movements.AddRange(page.Items.OfType<Movement>());
            if (page.IsLast)
            {
                return (movements, page.Balance);
            }

            after = page.Position;
        }
    }

    private static string Look(string number, BookingReference reference) => $"/savingsaccounts/external-id/{number}/transactions/external-id/{reference}";

    private static BookingRequest Booking(Direction direction, decimal amount) =>
        BookingRequest.Of(AccountNumber.Of(Number), direction, Money.Of(amount, Currency.FromCode("NZD")), NewReference());

    private static BookingReference NewReference() => BookingReference.Of(BookingReference.Prefix + Guid.NewGuid().ToString("N"));

    private FineractBackend Backend(LegacyBank bank) =>
        new(new FineractSettings(new Uri(bank.Address), LegacyBank.Tenant, LegacyBank.User, bank.Password), TimeProvider.System, _lines.Add, _lines.Add);
}
