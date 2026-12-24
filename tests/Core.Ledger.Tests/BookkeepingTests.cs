using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R14: whether lines balance, currency by currency. What the chart says of them is tested with the engine.</summary>
public sealed class BookkeepingTests
{
    [TestCase("debit 100.00 NZD, credit 100.00 NZD", "")]
    [TestCase("debit 100.00 NZD, credit 60.00 NZD, credit 40.00 NZD", "")]
    [TestCase("debit 100.00 NZD, credit 99.99 NZD", "NZD")]
    [TestCase("debit 100.00 USD, credit 100.00 NZD", "NZD USD")]
    [TestCase("debit 100.00 NZD, credit 5.00 USD, credit 100.00 NZD, debit 5.00 USD", "")]
    [TestCase("debit 100 JPY, credit 100 JPY, debit 1.005 KWD, credit 1.005 KWD", "")]
    [TestCase("debit 100 JPY, credit 100 JPY, debit 1.005 KWD, credit 1.004 KWD", "KWD")]
    [TestCase("debit 100.00 NZD, debit 100.00 NZD", "NZD")]
    public void Lines_balance_when_the_debits_of_each_currency_add_up_to_its_credits(string lines, string unbalanced) =>
        Assert.That(string.Join(' ', Bookkeeping.Unbalanced([.. lines.Split(", ").Select(Line)]).Select(currency => currency.Code)), Is.EqualTo(unbalanced));

    [Test]
    public void Lines_that_add_up_to_more_than_a_money_holds_can_balance()
    {
        var most = Money.Of(999_999_999_999_999.99m, Currency.FromCode("NZD"));
        PostingLine[] lines = [.. new[] { Side.Debit, Side.Debit, Side.Credit, Side.Credit }.Select(side => PostingLine.Of(GlAccountNumber.Of("1010"), side, most))];

        Assert.That(Bookkeeping.Unbalanced(lines), Is.Empty);
    }

    private static PostingLine Line(string text)
    {
        var parts = text.Split(' ');
        var amount = Money.Of(decimal.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), Currency.FromCode(parts[2]));
        return PostingLine.Of(GlAccountNumber.Of("1010"), parts[0] == "debit" ? Side.Debit : Side.Credit, amount);
    }
}
