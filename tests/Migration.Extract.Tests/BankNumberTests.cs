using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG2 R9 to R12: the bank's numbers, as the legacy side reads them, by the examples of the specs that own their forms.</summary>
public sealed class BankNumberTests
{
    [TestCase("C000001", true)]
    [TestCase("C100000", true)]
    [TestCase("C100001", false)]
    [TestCase("C999999", false)]
    public void A_customer_number_is_free_when_the_new_core_never_issues_it(string text, bool free)
    {
        var number = CustomerNumber.Read(text);

        Assert.That(number, Is.Not.Null);
        Assert.That(number!.IsFree, Is.EqualTo(free));
    }

    [TestCase("c000001")]
    [TestCase("C00001")]
    [TestCase("C0000001")]
    [TestCase("D000001")]
    [TestCase("C00000１")]
    [TestCase("C000001\n")]
    [TestCase(" C000001")]
    [TestCase("")]
    public void Another_text_is_no_customer_number(string text) => Assert.That(CustomerNumber.Read(text), Is.Null);

    /// <summary>The first of R11, and the six account numbers of the corporate customers (LG3 R6).</summary>
    [TestCase("99-0001-0000037-000", 3, true)]
    [TestCase("99-0001-0000002-000", 0, true)]
    [TestCase("99-0001-0000002-001", 0, true)]
    [TestCase("99-0001-0000010-000", 1, true)]
    [TestCase("99-0001-0000010-001", 1, true)]
    [TestCase("99-0001-0000029-000", 2, true)]
    [TestCase("99-0001-0000029-001", 2, true)]
    [TestCase("99-0001-0004257-000", 425, true)]
    [TestCase("99-0001-0500007-000", 50_000, false)]
    [TestCase("99-0001-0989981-000", 98_998, false)]
    public void An_account_number_has_its_serial_and_is_free_when_the_new_core_never_issues_it(string text, int serial, bool free)
    {
        var number = AccountNumber.Read(text);

        Assert.That(number, Is.Not.Null);
        Assert.That((number!.Serial, number.IsFree), Is.EqualTo((serial, free)));
    }

    [TestCase("99-0001-0000038-000", TestName = "Another_text_is_no_account_number(a wrong check digit)")]
    [TestCase("98-0001-0000037-000", TestName = "Another_text_is_no_account_number(another bank)")]
    [TestCase("99-0002-0000037-000", TestName = "Another_text_is_no_account_number(another branch)")]
    [TestCase("99-0001-0000037-00", TestName = "Another_text_is_no_account_number(a suffix of two)")]
    [TestCase("99-0001-0000037-0000", TestName = "Another_text_is_no_account_number(a suffix of four)")]
    [TestCase("99-0001-0990018-000", TestName = "Another_text_is_no_account_number(a base from 0990000 up that passes the check)")]
    [TestCase("99 0001 0000037 000", TestName = "Another_text_is_no_account_number(spaces)")]
    [TestCase("9900010000037000", TestName = "Another_text_is_no_account_number(no hyphens)")]
    [TestCase("99-0001-000003７-000", TestName = "Another_text_is_no_account_number(a digit of another script)")]
    [TestCase("", TestName = "Another_text_is_no_account_number(nothing)")]
    public void Another_text_is_no_account_number(string text) => Assert.That(AccountNumber.Read(text), Is.Null);

    [TestCase("49091850", "49091850")]
    [TestCase("35901981", "35901981")]
    [TestCase("49098576", "49098576")]
    [TestCase("136410132", "136410132")]
    [TestCase("049091850", "49091850")]
    [TestCase("10000009", "10000009")]
    [TestCase("199999990", "199999990")]
    [TestCase("10000191", "10000191", Description = "by the second weights")]
    public void A_tax_number_that_is_read_is_its_digits_with_no_zero_before_them(string text, string number) => AssertIs(text, TaxNumberSpelling.Read, number);

    [TestCase("49-091-850", "49091850")]
    [TestCase("136-410-132", "136410132")]
    [TestCase("--49091850", "49091850")]
    [TestCase("049-091-850-", "49091850")]
    public void One_that_is_none_until_its_hyphens_are_taken_out_is_spelled(string text, string number) => AssertIs(text, TaxNumberSpelling.Spelled, number);

    [TestCase("136410133")]
    [TestCase("136-410-133")]
    [TestCase("09999996")]
    [TestCase("200000005")]
    [TestCase("10000050")]
    public void Eight_or_nine_digits_that_are_none_fail(string text) => AssertIs(text, TaxNumberSpelling.Fails, null);

    [TestCase("9125568")]
    [TestCase("49 091 850")]
    [TestCase("applied for C000123")]
    [TestCase("1364101321")]
    [TestCase("４9091850")]
    [TestCase("---")]
    [TestCase("")]
    public void Anything_else_is_text(string text) => AssertIs(text, TaxNumberSpelling.Text, null);

    /// <summary>R8: a tax number that finds its way into a message says nothing.</summary>
    [Test]
    public void The_text_of_a_tax_number_does_not_hold_it() => Assert.That($"{TaxNumber.Of("49-091-850")}", Does.Not.Contain("091"));

    private static void AssertIs(string text, TaxNumberSpelling spelling, string? number)
    {
        var read = TaxNumber.Of(text);

        Assert.That((read.Spelling, read.Number), Is.EqualTo((spelling, number)));
    }
}
