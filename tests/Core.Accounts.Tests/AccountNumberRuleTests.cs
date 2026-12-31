using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R9 and R10: the form of an account number, New Zealand's rule, and the next account number that a rule gives.</summary>
public sealed class AccountNumberRuleTests
{
    private const string First = "99-0001-0500007-000";

    /// <summary>The rule as the hosts compose it.</summary>
    private static readonly NewZealandAccountNumberRule Rule = NewZealandAccountNumberRule.OfTheNewCore;

    [TestCase("T00000001")]
    [TestCase("9")]
    [TestCase("ABCDEFGHIJKLMNOPQRSTUVWXYZ-1234567")]
    public void A_text_of_1_to_34_capital_letters_digits_and_hyphens_is_an_account_number_to_all_but_the_rule(string text)
    {
        Assert.That(AccountNumber.TryOf(text, out var number), Is.True);
        Assert.That(number?.Value, Is.EqualTo(text));
        Assert.That(AccountNumber.Of(text), Is.EqualTo(number));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ABCDEFGHIJKLMNOPQRSTUVWXYZ-12345678")]
    [TestCase("t00000001")]
    [TestCase("T 1")]
    [TestCase("É1")]
    public void Any_other_text_is_none(string? text)
    {
        Assert.That(AccountNumber.TryOf(text, out var number), Is.False);
        Assert.That(number, Is.Null);
        Assert.That(() => AccountNumber.Of(text!), Throws.ArgumentException);
    }

    [TestCase(First)]
    [TestCase("99-0001-0989981-000")]
    [TestCase("99-0001-0000037-000", Description = "an account number of the legacy bank")]
    [TestCase("99-0001-0500007-001", Description = "any suffix is good")]
    public void An_account_number_of_the_bank_is_read(string text) => Assert.That(Rule.Read(text)?.Value, Is.EqualTo(text));

    [TestCase("99-0001-0500008-000", Description = "it fails the check")]
    [TestCase("99-0001-0500070-000", Description = "it fails the check")]
    [TestCase("98-0001-0500007-000", Description = "another bank")]
    [TestCase("99-0002-0500009-000", Description = "another branch")]
    [TestCase("99-0001-1500007-000", Description = "its base is not below 0990000")]
    [TestCase("9900010500007000")]
    [TestCase("99-0001-0500007-00")]
    [TestCase("99 0001 0500007 000")]
    [TestCase("99-0001-0500007-000 ")]
    [TestCase("99-0001-050000٧-000")]
    [TestCase("")]
    [TestCase(null)]
    public void Any_other_text_is_not_read(string? text) => Assert.That(Rule.Read(text), Is.Null);

    [Test]
    public void A_changed_digit_of_the_branch_number_or_of_the_last_six_of_the_base_is_found()
    {
        int[] branch = [3, 4, 5, 6];
        int[] lastSixOfTheBase = [9, 10, 11, 12, 13, 14];
        var changed = (
            from place in branch.Concat(lastSixOfTheBase)
            from digit in "0123456789"
            where digit != First[place]
            select $"{First[..place]}{digit}{First[(place + 1)..]}").ToList();

        Assert.That(changed, Has.Count.EqualTo(90));
        Assert.That(changed.Where(text => Rule.Read(text) is not null), Is.Empty);
    }

    [TestCase(0, First)]
    [TestCase(1, "99-0001-0500015-000")]
    [TestCase(2, "99-0001-0500023-000")]
    [TestCase(3, "99-0001-0500031-000")]
    [TestCase(5, "99-0001-0500058-000")]
    [TestCase(48_998, "99-0001-0989981-000")]
    public void A_serial_gives_its_account_number(int place, string number) => Assert.That(Rule.Issue(place), Is.EqualTo(Issued(number)));

    [TestCase(4)]
    [TestCase(48_999)]
    public void One_serial_in_eleven_gives_none(int place) => Assert.That(Rule.Issue(place), Is.EqualTo(new IssuedAccountNumber.NoneForThisSerial()));

    [Test]
    public void After_the_last_serial_there_is_none_left()
    {
        Assert.That(Rule.Issue(49_000), Is.EqualTo(new IssuedAccountNumber.NoSerialLeft()));
        Assert.That(Rule.Issue(int.MaxValue), Is.EqualTo(new IssuedAccountNumber.NoSerialLeft()));
    }

    [Test]
    public void The_rule_reads_each_of_the_account_numbers_that_it_issues()
    {
        var numbers = Enumerable.Range(0, 49_000).Select(Rule.Issue).OfType<IssuedAccountNumber.Issued>().Select(issued => issued.Number).ToList();

        Assert.That(numbers, Has.Count.EqualTo(44_546));
        Assert.That(numbers.Distinct().Count(), Is.EqualTo(44_546));
        Assert.That(numbers.Where(number => !number.Equals(Rule.Read(number.Value))), Is.Empty);
        Assert.That(numbers.Where(number => !number.Value.EndsWith("-000", StringComparison.Ordinal)), Is.Empty);
    }

    [Test]
    public void The_next_account_number_passes_over_a_serial_that_gives_none()
    {
        Assert.That(NextAccountNumber.From(Rule, 3), Is.EqualTo(new NextAccountNumber(AccountNumber.Of("99-0001-0500031-000"), 4)));
        Assert.That(NextAccountNumber.From(Rule, 4), Is.EqualTo(new NextAccountNumber(AccountNumber.Of("99-0001-0500058-000"), 6)));
        Assert.That(NextAccountNumber.From(Rule, 48_999), Is.Null);
        Assert.That(NextAccountNumber.From(Rule, 49_000), Is.Null);
    }

    [Test]
    public void With_the_serials_of_the_legacy_bank_the_rule_issues_what_the_legacy_bank_has()
    {
        var legacy = new NewZealandAccountNumberRule("99", "0001", 0, 49_999);

        Assert.That(legacy.Issue(3), Is.EqualTo(Issued("99-0001-0000037-000")));
        Assert.That(legacy.Issue(7), Is.EqualTo(new IssuedAccountNumber.NoneForThisSerial()));
    }

    /// <summary>MG3 R11: an account is taken on only with a number that no serial of the rule will ever give.</summary>
    [TestCase(First, true)]
    [TestCase("99-0001-0500007-001", true, Description = "whatever its suffix")]
    [TestCase("99-0001-0989981-000", true, Description = "the last that the rule issues")]
    [TestCase("99-0001-0000037-000", false, Description = "an account number of the legacy bank")]
    public void An_account_number_is_one_of_the_rules_own_serials_or_not(string text, bool isIts) =>
        Assert.That(() => Rule.IsOfItsSerials(AccountNumber.Of(text)), Is.EqualTo(isIts));

    [Test]
    public void The_last_account_number_before_the_first_serial_is_none_of_the_rules_own()
    {
        var before = new NewZealandAccountNumberRule("99", "0001", 0, 49_999);
        var last = Enumerable.Range(0, 50_000).Select(before.Issue).OfType<IssuedAccountNumber.Issued>().Last().Number;

        Assert.That(Rule.Read(last.Value), Is.EqualTo(last));
        Assert.That(() => Rule.IsOfItsSerials(last), Is.False);
        Assert.That(() => before.IsOfItsSerials(last), Is.True, "a rule with other serials answers by its own");
        Assert.That(() => before.IsOfItsSerials(AccountNumber.Of(First)), Is.False);
    }

    [Test]
    public void What_the_rule_issues_it_calls_its_own() => Assert.That(
        () => Enumerable.Range(0, 49_000).Select(Rule.Issue).OfType<IssuedAccountNumber.Issued>().Count(issued => !Rule.IsOfItsSerials(issued.Number)), Is.Zero);

    [Test]
    public void A_rule_of_another_form_answers_by_its_own_serials()
    {
        var another = new AnotherRule();

        Assert.That(another.IsOfItsSerials(AccountNumber.Of("T00000001")), Is.True);
        Assert.That(another.IsOfItsSerials(AccountNumber.Of("T50000000")), Is.False);
    }

    [TestCase("9", "0001", 0, 1)]
    [TestCase("99", "001", 0, 1)]
    [TestCase("9A", "0001", 0, 1)]
    [TestCase("99", "0001", -1, 1)]
    [TestCase("99", "0001", 2, 1)]
    [TestCase("99", "0001", 0, 99_000)]
    public void A_rule_is_made_of_a_bank_number_a_branch_number_and_serials_whose_bases_are_below_0990000(string bank, string branch, int first, int last) =>
        Assert.That(() => new NewZealandAccountNumberRule(bank, branch, first, last), Throws.InstanceOf<ArgumentException>());

    private static IssuedAccountNumber Issued(string number) => new IssuedAccountNumber.Issued(AccountNumber.Of(number));
}
