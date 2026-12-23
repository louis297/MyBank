using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R8 and R10: what is recorded of an inward payment, and a request id that was used.</summary>
public sealed class InjectingTests : ClearingFixture
{
    [Test]
    public async Task A_first_request_records_the_payment_its_credit_and_that_the_credit_waits()
    {
        var (request, payment) = (NewRequest(), Inward());

        var outcome = await Inject(request, payment);

        var kept = (await InwardInStore(payment.Account)).Single();
        var record = kept.Record;
        Assert.That(outcome, Is.EqualTo(new InjectOutcome.Recorded(record.InwardPaymentId)));
        Assert.That(record.InwardPaymentId, Does.Match("^[0-9a-f]{32}$"));
        Assert.That(
            (record.RequestId, record.Amount, record.PayerName, record.PayerAccount, record.Reference, record.InjectedBy, record.InjectedAt),
            Is.EqualTo((request.Text, Nzd(250m), "Aroha Ngāta", "12-3456-0123456-000", "INV 20417", Operator, Now)));
        var booking = kept.Bookings.Single();
        Assert.That((booking.Direction, booking.PaymentId, booking.RecordedAt), Is.EqualTo(("credit", (string?)null, Now)));
        Assert.That(BookingReference.TryOf(booking.BookingReference, out _), Is.True);
        Assert.That(kept.Clearing.Select(row => (row.BookingReference, row.State, row.WindowNumber, row.Since)), Is.EqualTo(new[] { (booking.BookingReference, "waiting", (int?)null, Now) }));
        Assert.That(Backend.Asked, Is.Empty);
    }

    [Test]
    public async Task The_same_again_is_given_the_same_id_and_records_nothing_more()
    {
        var (request, payment) = (NewRequest(), Inward());
        var first = await Inject(request, payment);
        Time.Advance(TimeSpan.FromSeconds(5));

        Assert.That(await Inject(request, payment), Is.EqualTo(first));

        var kept = (await InwardInStore(payment.Account)).Single();
        Assert.That((kept.Record.InjectedAt, kept.Bookings.Count, kept.Clearing.Count), Is.EqualTo((Now, 1, 1)));
    }

    [Test]
    public async Task An_amount_written_another_way_is_the_same_request()
    {
        Assert.That(Money.TryRead("250.5", Currency.FromCode("NZD"), out var shorter), Is.True);
        Assert.That(Money.TryRead("250.50", Currency.FromCode("NZD"), out var longer), Is.True);
        var (request, payment) = (NewRequest(), Inward());

        var first = await Inject(request, payment with { Amount = shorter! });

        Assert.That(await Inject(request, payment with { Amount = longer! }), Is.EqualTo(first));
    }

    private static IEnumerable<TestCaseData> Others()
    {
        yield return Other("Another account to pay into", payment => payment with { Account = Account() });
        yield return Other("Another amount", payment => payment with { Amount = Nzd(250.01m) });
        yield return Other("Another currency", payment => payment with { Amount = Money.Of(250m, Currency.FromCode("USD")) });
        yield return Other("The payer's name with a full stop", payment => payment with { Payer = payment.Payer with { Name = "Aroha Ngāta." } });
        yield return Other("Another account of the payer", payment => payment with { Payer = payment.Payer with { Account = "12-3456-0123456-001" } });
        yield return Other("Another reference", payment => payment with { Reference = "INV 20418" });
        yield return Other("No reference", payment => payment with { Reference = null });

        static TestCaseData Other(string name, Func<InwardPayment, InwardPayment> change) => new TestCaseData(change).SetName(name);
    }

    [TestCaseSource(nameof(Others))]
    public async Task The_same_request_id_with_other_content_is_refused_and_changes_nothing(Func<InwardPayment, InwardPayment> change)
    {
        var (request, payment) = (NewRequest(), Inward());
        await Inject(request, payment);
        var before = (await InwardInStore(payment.Account)).Single();
        var other = change(payment);

        Assert.That(await Inject(request, other), Is.EqualTo(new InjectOutcome.RequestIdReused()));

        var after = (await InwardInStore(payment.Account)).Single();
        Assert.That(
            (after.Record.InwardPaymentId, after.Record.Amount, after.Record.PayerName, after.Record.PayerAccount, after.Record.Reference, after.Bookings.Count),
            Is.EqualTo((before.Record.InwardPaymentId, Nzd(250m), "Aroha Ngāta", "12-3456-0123456-000", "INV 20417", 1)));
        if (other.Account != payment.Account)
        {
            Assert.That(await InwardInStore(other.Account), Is.Empty);
        }

        Assert.That(Log.Entries.Count(entry => entry.Level == LogLevel.Warning), Is.EqualTo(1));
        AssertNobodyIsLogged(Log.Entries.Select(entry => entry.Message));
    }

    [Test]
    public async Task Another_request_id_with_the_same_content_is_a_second_payment()
    {
        var payment = Inward();

        var first = await Inject(NewRequest(), payment);
        var second = await Inject(NewRequest(), payment);

        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That(await InwardInStore(payment.Account), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Of_twenty_at_once_one_writes_and_every_one_is_given_its_id()
    {
        var (request, payment) = (NewRequest(), Inward());

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Inject(request, payment))));

        var kept = (await InwardInStore(payment.Account)).Single();
        Assert.That(outcomes, Is.All.EqualTo(new InjectOutcome.Recorded(kept.Record.InwardPaymentId)));
        Assert.That((kept.Bookings.Count, kept.Clearing.Count), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Texts_are_kept_code_point_for_code_point()
    {
        var name = string.Concat(Enumerable.Repeat("\U0001F33F", 140));
        var (long_, macron) = (Inward() with { Payer = new Payer(name, "a") }, Inward() with { Payer = new Payer("Te Whānau Trading Company", "a"), Reference = null });

        await Inject(NewRequest(), long_);
        await Inject(NewRequest(), macron);

        Assert.That((await InwardInStore(long_.Account)).Single().Record.PayerName, Is.EqualTo(name));
        var kept = (await InwardInStore(macron.Account)).Single().Record;
        Assert.That((kept.PayerName, kept.Reference), Is.EqualTo(("Te Whānau Trading Company", (string?)null)));
    }

    [TestCase("JPY", "1050")]
    [TestCase("KWD", "1.234")]
    public async Task An_amount_is_kept_in_its_currency(string currency, string amount)
    {
        Assert.That(Money.TryRead(amount, Currency.FromCode(currency), out var money), Is.True);
        var payment = Inward() with { Amount = money! };

        await Inject(NewRequest(), payment);

        Assert.That((await InwardInStore(payment.Account)).Single().Record.Amount, Is.EqualTo(money));
    }

    [Test]
    public async Task One_entry_of_the_log_says_what_was_recorded_and_not_from_whom()
    {
        var (request, payment) = (NewRequest(), Inward());

        var outcome = (InjectOutcome.Recorded)await Inject(request, payment);
        await Inject(request, payment);

        var said = Log.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message).ToList();
        Assert.That(said, Has.Count.EqualTo(1));
        Assert.That(said[0], Does.Contain(outcome.InwardPaymentId).And.Contain(payment.Account.Text).And.Contain("250.00 NZD").And.Contain(Operator));
        AssertNobodyIsLogged(Log.Entries.Select(entry => entry.Message));
    }
}

/// <summary>CH5 R8 and R9: the form of a request to inject an inward payment.</summary>
public sealed class InwardPaymentFormTests
{
    private static readonly string Sound = """
        {
          "requestId": "2026-12-23-inward-1",
          "accountNumber": "99-0001-0000002-000",
          "amount": { "amount": "250.00", "currency": "NZD" },
          "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" },
          "reference": "INV 20417"
        }
        """;

    [Test]
    public void A_sound_request_is_read_as_it_was_sent()
    {
        Assert.That(InwardPaymentForm.Problem(Fields(Sound), out var request, out var payment), Is.Null);

        Assert.That(request, Is.EqualTo(RequestId.Of("2026-12-23-inward-1")));
        Assert.That(payment, Is.EqualTo(new InwardPayment(
            AccountNumber.Of("99-0001-0000002-000"), Money.Of(250m, Currency.FromCode("NZD")), new Payer("Aroha Ngāta", "12-3456-0123456-000"), "INV 20417")));
    }

    [Test]
    public void A_reference_may_be_left_out_and_a_name_has_140_characters_outside_the_basic_plane()
    {
        var name = string.Concat(Enumerable.Repeat("\U0001F33F", 140));

        Assert.That(
            InwardPaymentForm.Problem(Fields(Sound.Replace("Aroha Ngāta", name, StringComparison.Ordinal).Replace(",\n  \"reference\": \"INV 20417\"", "", StringComparison.Ordinal)), out _, out var payment),
            Is.Null);

        Assert.That((payment!.Payer.Name, payment.Reference), Is.EqualTo((name, (string?)null)));
    }

    private static IEnumerable<TestCaseData> Outside()
    {
        yield return Case("A request id of 36 characters", "2026-12-23-inward-1", new string('a', 36), "'requestId'");
        yield return Case("A request id with an underscore", "2026-12-23-inward-1", "inward_1", "'requestId'");
        yield return Case("An account number with no hyphens", "99-0001-0000002-000", "9900010000002000", "'accountNumber'");
        yield return Case("An amount with a member more", "\"currency\": \"NZD\"", "\"currency\": \"NZD\", \"note\": \"x\"", "'amount.note'");
        yield return Case("An amount with no currency", ", \"currency\": \"NZD\"", "", "'amount.currency'");
        yield return Case("An amount that is a number", "\"250.00\"", "250.00", "'amount.amount'");
        yield return Case("A currency the bank does not know", "NZD", "XXX", "'amount.currency'");
        yield return Case("An amount of zero", "250.00", "0", "'amount.amount'");
        yield return Case("An amount below zero", "250.00", "-1.00", "'amount.amount'");
        yield return Case("An amount finer than its currency", "250.00", "10.505", "'amount.amount'");
        yield return Case("An amount with an exponent", "250.00", "1e2", "'amount.amount'");
        yield return Case("An amount of 22 characters", "250.00", "10.5000000000000000000", "'amount.amount'");
        yield return Case("Half a yen", "\"250.00\", \"currency\": \"NZD\"", "\"1050.5\", \"currency\": \"JPY\"", "'amount.amount'");
        yield return Case("A payer with no account", ", \"account\": \"12-3456-0123456-000\"", "", "'payer.account'");
        yield return Case("A payer with a member more", "\"payer\": {", "\"payer\": { \"bank\": \"x\",", "'payer.bank'");
        yield return Case("A payer's name of 141 characters", "Aroha Ngāta", new string('a', 141), "'payer.name'");
        yield return Case("A payer's name with a line feed", "Aroha Ngāta", "Aroha\\nNgāta", "'payer.name'");
        yield return Case("A payer's name that is no text", "Aroha Ngāta", "\\ud800", "'payer.name'");
        yield return Case("A payer's account of 35 characters", "12-3456-0123456-000", new string('1', 35), "'payer.account'");
        yield return Case("A reference of 141 characters", "INV 20417", new string('a', 141), "'reference'");
        yield return Case("An empty reference", "INV 20417", "", "'reference'");

        static TestCaseData Case(string name, string of, string by, string field) => new TestCaseData(of, by, field).SetName(name);
    }

    [TestCaseSource(nameof(Outside))]
    public void A_value_outside_its_form_is_refused_with_a_text_that_names_the_field(string of, string by, string field)
    {
        Assert.That(Sound, Does.Contain(of));

        var problem = InwardPaymentForm.Problem(Fields(Sound.Replace(of, by, StringComparison.Ordinal)), out var request, out var payment);

        Assert.That(problem, Is.Not.Null.And.Contains(field));
        Assert.That((request, payment), Is.EqualTo(((RequestId?)null, (InwardPayment?)null)));
    }

    private static Dictionary<string, JsonElement> Fields(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(member => member.Name, member => member.Value.Clone());
    }
}
