using System.Globalization;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R4 and R5: a statement, and a balance as ISO 20022 writes it, with values.</summary>
public class StatementTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate Date = BusinessDate.Of(2026, 12, 6);

    [TestCase("NZD", "125.00", "125.00", Direction.Credit)]
    [TestCase("NZD", "-10.00", "10.00", Direction.Debit)]
    [TestCase("NZD", "0", "0.00", Direction.Credit)]
    [TestCase("JPY", "1050", "1050", Direction.Credit)]
    public void A_balance_as_iso_writes_it_has_no_sign_and_says_credit_or_debit(string currency, string balance, string amount, Direction direction)
    {
        var written = IndicatedBalance.Of(Money.Of(decimal.Parse(balance, CultureInfo.InvariantCulture), Currency.FromCode(currency)));

        Assert.That((written.Amount.ToString(), written.Amount.Currency.Code, written.Direction), Is.EqualTo((amount, currency, direction)));
    }

    [Test]
    public void A_statement_has_the_entries_between_the_two_sequence_numbers_of_its_day()
    {
        var statement = Of(after: 1, last: 3, 2, 3);

        Assert.That(statement.Entries.Select(entry => entry.Served.SequenceNumber), Is.EqualTo(new long[] { 2, 3 }));
        Assert.That(statement.Currency, Is.EqualTo(Nzd));
    }

    [Test]
    public void A_statement_of_a_day_with_no_entry_has_none() => Assert.That(Of(after: 3, last: 3).Entries, Is.Empty);

    [TestCase(new long[] { 1, 2, 3 }, TestName = "A_statement_refuses_entries_that_begin_too_early")]
    [TestCase(new long[] { 3 }, TestName = "A_statement_refuses_entries_that_begin_too_late")]
    [TestCase(new long[] { 2, 4 }, TestName = "A_statement_refuses_entries_that_leave_one_out")]
    [TestCase(new long[] { 2 }, TestName = "A_statement_refuses_entries_that_end_too_early")]
    [TestCase(new long[] { 2, 3, 4 }, TestName = "A_statement_refuses_entries_that_go_past_the_last")]
    [TestCase(new long[] { 3, 2 }, TestName = "A_statement_refuses_entries_in_another_order")]
    [TestCase(new long[] { }, TestName = "A_statement_refuses_no_entry_where_there_are_two")]
    public void Refuses(long[] numbers) => Assert.That(() => Of(after: 1, last: 3, numbers), Throws.ArgumentException);

    private static Statement Of(long after, long last, params long[] numbers) => Statement.Of(
        AccountNumber.Of("99-0001-0000002-000"),
        new StatementDay(Date, "s1", after, last, Money.Zero(Nzd), Money.Zero(Nzd), DateTimeOffset.UnixEpoch),
        [.. numbers.Select(number => new StatedEntry(
            new ServedEntry(
                number, $"e{number}", Direction.Credit, Money.Of(1m, Nzd), Money.Of(1m, Nzd), Date, Date, MovementKind.Ordinary,
                EndToEndId: null, Counterparty: null, Reference: null, ReturnOf: null, ReturnReason: null),
            EntryOrigin.Movement))]);
}
