namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R20 to R22: the account number's form, its check, and the legacy bank's bank and branch numbers.</summary>
public sealed class AccountNumberTests
{
    /// <summary>The eight numbers under the rules of LG2: the serials 000000 to 000006 and 000008, suffix 000.</summary>
    public static readonly string[] Eight =
    [
        "99-0001-0000002-000",
        "99-0001-0000010-000",
        "99-0001-0000029-000",
        "99-0001-0000037-000",
        "99-0001-0000045-000",
        "99-0001-0000053-000",
        "99-0001-0000061-000",
        "99-0001-0000088-000",
    ];

    [TestCaseSource(nameof(Eight))]
    public void Each_of_the_eight_is_read_gives_its_text_back_and_has_its_four_parts(string text)
    {
        var reading = AccountNumber.Read(text);

        Assert.That(reading.Problem, Is.Null, reading.Reason);
        var number = reading.Number!;
        Assert.That(number.ToString(), Is.EqualTo(text));
        Assert.That(number.Bank, Is.EqualTo("99"));
        Assert.That(number.Branch, Is.EqualTo("0001"));
        Assert.That(number.Base, Is.EqualTo(text[8..15]));
        Assert.That(number.Suffix, Is.EqualTo("000"));
    }

    [Test]
    public void A_number_whose_digits_do_not_add_up_does_not_pass_the_check()
    {
        var reading = AccountNumber.Read("99-0001-0000003-000");

        Assert.That(reading.Number, Is.Null);
        Assert.That(reading.Problem, Is.EqualTo(AccountNumberProblem.Check));
    }

    /// <summary>The positions in the text of the branch number's digits and of the base's last six.</summary>
    private static readonly int[] CheckedPositions = [3, 4, 5, 6, 9, 10, 11, 12, 13, 14];

    [TestCaseSource(nameof(Eight))]
    public void Each_change_of_one_digit_of_the_branch_or_of_the_last_six_of_the_base_does_not_pass(string text)
    {
        foreach (var position in CheckedPositions)
        {
            foreach (var digit in "0123456789".Where(digit => digit != text[position]))
            {
                var changed = text[..position] + digit + text[(position + 1)..];

                Assert.That(AccountNumber.Read(changed).Problem, Is.EqualTo(AccountNumberProblem.Check), changed);
            }
        }
    }

    [TestCase("9900010000002000", TestName = "No hyphens")]
    [TestCase("99 0001-0000002-000", TestName = "A space for a hyphen")]
    [TestCase("990-001-0000002-000", TestName = "A hyphen in another place")]
    [TestCase("99-0001-0000002-00", TestName = "A suffix of two digits")]
    [TestCase("99-0001-00000002-000", TestName = "A base of eight digits")]
    [TestCase("99-0001-000000A-000", TestName = "A letter")]
    [TestCase("99-0001-000000٢-000", TestName = "A digit that is not ASCII")]
    [TestCase("", TestName = "Nothing at all")]
    public void Text_not_in_the_form_is_refused_and_the_reason_says_the_form_is_wrong(string text)
    {
        var reading = AccountNumber.Read(text);

        Assert.That(reading.Number, Is.Null);
        Assert.That(reading.Problem, Is.EqualTo(AccountNumberProblem.Form));
        Assert.That(reading.Reason, Does.Contain("form"));
    }

    [Test]
    public void Null_is_refused_as_not_in_the_form()
    {
        Assert.That(AccountNumber.Read(null).Problem, Is.EqualTo(AccountNumberProblem.Form));
    }

    [TestCase("01-0242-0100194-000", TestName = "Another bank's number that passes the check")]
    [TestCase("99-0002-0000004-000", TestName = "The branch 0002 with digits that pass the check")]
    public void A_number_that_passes_the_check_but_is_not_the_legacy_banks_is_refused(string text)
    {
        var reading = AccountNumber.Read(text);

        Assert.That(reading.Number, Is.Null);
        Assert.That(reading.Problem, Is.EqualTo(AccountNumberProblem.NotLegacyBank));
    }

    [TestCase("99-0001-0990000-000")]
    [TestCase("99-0001-0990001-000")]
    [TestCase("99-0001-0990012-000")]
    [TestCase("99-0001-1000000-000")]
    [TestCase("99-0001-9999999-000")]
    public void A_base_of_0990000_or_more_is_refused_whatever_its_digits_add_up_to(string text)
    {
        var reading = AccountNumber.Read(text);

        Assert.That(reading.Number, Is.Null);
        Assert.That(reading.Problem, Is.EqualTo(AccountNumberProblem.BaseTooHigh));
    }

    [Test]
    public void Two_numbers_read_from_the_same_text_are_equal_and_two_that_differ_in_the_suffix_are_not()
    {
        var first = AccountNumber.Read("99-0001-0000029-000").Number;
        var second = AccountNumber.Read("99-0001-0000029-000").Number;
        var other = AccountNumber.Read("99-0001-0000029-001").Number;

        Assert.That(first, Is.Not.Null);
        Assert.That(other, Is.Not.Null);
        Assert.That(first, Is.EqualTo(second));
        Assert.That(first!.GetHashCode(), Is.EqualTo(second!.GetHashCode()));
        Assert.That(first, Is.Not.EqualTo(other));
    }
}
