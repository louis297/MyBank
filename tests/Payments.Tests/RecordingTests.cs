using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R17 to R19 and R23: what is recorded of an instruction, and an instruction id that was used.</summary>
public sealed class RecordingTests : PaymentsFixture
{
    private static readonly TakingOutcome Later = new TakingOutcome.TryAgainLater();
    private static readonly TakingOutcome OtherContent = new TakingOutcome.UsedWithOtherContent();

    /// <summary>The backend gives no answer: what these tests read is the record alone.</summary>
    [SetUp]
    public void NoAnswer() => Backend.Answer = new BookingAnswer.TryAgainLater("no answer in this test");

    [Test]
    public async Task A_first_instruction_is_recorded_with_its_debit_and_the_state_received()
    {
        var instruction = Instruction();

        await Take(instruction);

        var kept = await TheOne();
        var record = kept.Record;
        Assert.That(
            (record.CorporateCustomerId, record.InstructionId, record.AccountNumber, record.Amount, record.PayeeName, record.PayeeAccount, record.Reference),
            Is.EqualTo((Customer, instruction.InstructionId, instruction.Account.Text, Nzd(600m), "Harbour Supplies Ltd", "06-0501-0987654-001", "Order 88")));
        Assert.That(record.PaymentId, Does.Match("^[0-9a-f]{32}$"));
        Assert.That((record.ReceivedAt, kept.Bookings.Single().RecordedAt, kept.States.Single().Since), Is.EqualTo((Now, Now, Now)));
        Assert.That(BookingReference.TryOf(kept.Bookings.Single().BookingReference, out _), Is.True);
        Assert.That((kept.Bookings.Single().Direction, kept.States.Single().State), Is.EqualTo(("debit", "received")));
    }

    [TestCase("JPY", "1050")]
    [TestCase("KWD", "1.234")]
    public async Task An_amount_is_kept_in_its_currency_and_a_reference_may_be_left_out(string currency, string amount)
    {
        Assert.That(Money.TryRead(amount, Currency.FromCode(currency), out var money), Is.True);

        await Take(Instruction() with { Amount = money!, Reference = null });

        var record = (await TheOne()).Record;
        Assert.That((record.Amount, record.Reference), Is.EqualTo((money, (string?)null)));
    }

    [Test]
    public async Task The_same_again_records_nothing_more()
    {
        var instruction = Instruction();
        await Take(instruction);
        var first = await TheOne();
        Time.Advance(TimeSpan.FromSeconds(5));

        Assert.That(await Take(instruction), Is.EqualTo(Later));

        var again = await TheOne();
        Assert.That((again.Record.PaymentId, again.Record.ReceivedAt), Is.EqualTo((first.Record.PaymentId, Now)));
        Assert.That(again.Bookings.Single().BookingReference, Is.EqualTo(first.Bookings.Single().BookingReference));
    }

    [TestCase("accepted", null)]
    [TestCase("rejected", "AM04")]
    public async Task An_instruction_that_has_an_answer_is_given_it_again(string answer, string? reason)
    {
        var instruction = Instruction();
        await Take(instruction);
        var id = (await TheOne()).Record.PaymentId;
        await WriteAnswer(id, answer, reason);

        var outcome = await Take(instruction);

        Assert.That(outcome, Is.EqualTo(new TakingOutcome.Answered(id, reason is null ? new PaymentAnswer.Accepted() : new PaymentAnswer.Rejected(reason))));
        Assert.That(await InStore(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_amount_written_another_way_is_the_same_instruction()
    {
        Assert.That(Money.TryRead("600.5", Currency.FromCode("NZD"), out var shorter), Is.True);
        Assert.That(Money.TryRead("600.50", Currency.FromCode("NZD"), out var longer), Is.True);
        var instruction = Instruction() with { Amount = shorter! };
        await Take(instruction);
        var id = (await TheOne()).Record.PaymentId;
        await WriteAnswer(id, "accepted", null);

        Assert.That(await Take(instruction with { Amount = longer! }), Is.EqualTo(new TakingOutcome.Answered(id, new PaymentAnswer.Accepted())));
    }

    private static IEnumerable<TestCaseData> Others()
    {
        yield return Other("Another account", instruction => instruction with { Account = Account() });
        yield return Other("Another amount", instruction => instruction with { Amount = Nzd(600.01m) });
        yield return Other("Another currency", instruction => instruction with { Amount = Money.Of(600m, Currency.FromCode("USD")) });
        yield return Other("A name with a full stop", instruction => instruction with { Payee = instruction.Payee with { Name = "Harbour Supplies Ltd." } });
        yield return Other("A name with a space at its end", instruction => instruction with { Payee = instruction.Payee with { Name = "Harbour Supplies Ltd " } });
        yield return Other("Another account of the payee", instruction => instruction with { Payee = instruction.Payee with { Account = "06-0501-0987654-002" } });
        yield return Other("The reference in lower case", instruction => instruction with { Reference = "order 88" });
        yield return Other("No reference", instruction => instruction with { Reference = null });

        static TestCaseData Other(string name, Func<PaymentInstruction, PaymentInstruction> change) => new TestCaseData(change).SetName(name);
    }

    [TestCaseSource(nameof(Others))]
    public async Task The_same_instruction_id_with_other_content_is_refused_and_changes_nothing(Func<PaymentInstruction, PaymentInstruction> change)
    {
        var instruction = Instruction();
        await Take(instruction);
        var before = await TheOne();

        Assert.That(await Take(change(instruction)), Is.EqualTo(OtherContent));

        var after = await TheOne();
        Assert.That((after.Record.PaymentId, after.Record.Amount, after.Record.PayeeName, after.Record.Reference), Is.EqualTo((before.Record.PaymentId, Nzd(600m), "Harbour Supplies Ltd", "Order 88")));
        Assert.That(after.Bookings.Select(row => row.BookingReference), Is.EqualTo(before.Bookings.Select(row => row.BookingReference)));
        Assert.That(Log.Entries.Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("other content", StringComparison.Ordinal)).Select(entry => entry.Message), Has.One.Contains(before.Record.PaymentId));
        AssertNoPayeeIsLogged();
    }

    [Test]
    public async Task An_instruction_with_no_reference_followed_by_one_with_it_is_other_content()
    {
        var instruction = Instruction();
        await Take(instruction with { Reference = null });

        Assert.That(await Take(instruction), Is.EqualTo(OtherContent));
    }

    [Test]
    public async Task The_same_instruction_id_of_another_corporate_customer_is_another_instruction()
    {
        var instruction = Instruction();
        var other = NewCustomer();
        await Take(instruction);
        await Take(instruction with { CorporateCustomerId = other, Account = Account() });

        Assert.That((await TheOne(other)).Record.PaymentId, Is.Not.EqualTo((await TheOne()).Record.PaymentId));
    }

    [Test]
    public async Task Of_twenty_at_once_one_writes_the_record()
    {
        var instruction = Instruction();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Take(instruction))));

        Assert.That(outcomes, Is.All.EqualTo(Later));
        Assert.That(await InStore(), Has.Count.EqualTo(1));
        Assert.That(Log.Entries.Count(entry => entry.Level == LogLevel.Information), Is.EqualTo(1));
    }

    [Test]
    public async Task One_entry_of_level_Information_says_what_was_recorded_and_holds_nothing_of_the_payee()
    {
        var instruction = Instruction();
        await Take(instruction);
        await Take(instruction);

        var recorded = Log.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message).ToList();
        Assert.That(recorded, Has.Count.EqualTo(1));
        Assert.That(
            recorded[0],
            Does.Contain((await TheOne()).Record.PaymentId).And.Contain(Customer).And.Contain(instruction.InstructionId)
                .And.Contain(instruction.Account.Text).And.Contain("600.00 NZD"));
        AssertNoPayeeIsLogged();
    }
}
