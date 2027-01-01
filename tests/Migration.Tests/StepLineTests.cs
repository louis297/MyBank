using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Plans;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R16: a line of a plan gives the step that it says, by the forms of LG3 R18 and MG6 R20, and a line in no such form gives none.</summary>
public sealed class StepLineTests
{
    private const string Account = "99-0001-0000037-000";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

    private static Step? Read(string line) => StepLine.Read(line, NewZealandAccountNumberRule.OfTheNewCore);

    private static Step Of(int number, StepKind kind) => new() { Reference = Reference($"GEN-20261219-{number:D5}"), Kind = kind };

    private static Step OfAccount(int number, StepKind kind) => Of(number, kind) with { Account = AccountNumber.Of(Account) };

    private static GeneratorReference Reference(string text) => GeneratorReference.TryOf(text, out var reference) ? reference : throw new AssertionException($"{text} is no generator reference");

    /// <summary>One line of each form, and the step that it says.</summary>
    private static Dictionary<string, Func<Step>> Steps => new()
    {
        ["GEN-20261219-00001 change-rate SNZD 4.38"] = () => Of(1, StepKind.ChangeRate),
        ["GEN-20261219-00002 open-customer C000001 entity Demo Corporate 1 Limited"] = () => Of(2, StepKind.OpenCustomer),
        ["GEN-20261219-00003 open-customer C000004 person David White"] = () => Of(3, StepKind.OpenCustomer),
        ["GEN-20261219-00004 open-customer C000057 person David White dated 2025-06-17"] = () => Of(4, StepKind.OpenCustomer) with { Dated = BusinessDate.Of(2025, 6, 17) },
        [$"GEN-20261219-00005 open-account {Account} C000001 CNZD"] = () => OfAccount(5, StepKind.OpenAccount),
        [$"GEN-20261219-00006 open-account {Account} C000057 SNZD dated 2025-06-17"] = () => OfAccount(6, StepKind.OpenAccount) with { Dated = BusinessDate.Of(2025, 6, 17) },
        [$"GEN-20261219-00007 apply-account {Account} C000310 SUSD"] = () => OfAccount(7, StepKind.ApplyAccount),
        [$"GEN-20261219-00008 deposit {Account} 250000.00 NZD"] = () => OfAccount(8, StepKind.Deposit) with { Amount = Money.Of(250_000m, Nzd) },
        [$"GEN-20261219-00009 withdrawal {Account} 1234.56 NZD"] = () => OfAccount(9, StepKind.Withdrawal) with { Amount = Money.Of(1234.56m, Nzd) },
        [$"GEN-20261219-00010 deposit {Account} 1.00 NZD dated 2026-12-01"] = () => OfAccount(10, StepKind.Deposit) with { Amount = Money.Of(1m, Nzd), Dated = BusinessDate.Of(2026, 12, 1) },
        [$"GEN-20261219-00011 withdrawal {Account} 120.00 NZD dated 2026-12-18"] = () => OfAccount(11, StepKind.Withdrawal) with { Amount = Money.Of(120m, Nzd), Dated = BusinessDate.Of(2026, 12, 18) },
        [$"GEN-20261219-00012 hold {Account} 0.05 NZD"] = () => OfAccount(12, StepKind.Hold) with { Amount = Money.Of(0.05m, Nzd) },
        [$"GEN-20261219-00013 release {Account} GEN-20261202-00008"] = () => OfAccount(13, StepKind.Release) with { Names = Reference("GEN-20261202-00008") },
        [$"GEN-20261219-00014 undo {Account} GEN-20261105-00017"] = () => OfAccount(14, StepKind.Undo) with { Names = Reference("GEN-20261105-00017") },
        [$"GEN-20261219-00015 block {Account} debits"] = () => OfAccount(15, StepKind.Block) with { Blocked = BlockedFor.Debits },
        [$"GEN-20261219-00016 block {Account} credits"] = () => OfAccount(16, StepKind.Block) with { Blocked = BlockedFor.Credits },
        [$"GEN-20261219-00017 block {Account} all"] = () => OfAccount(17, StepKind.Block) with { Blocked = BlockedFor.All },
        [$"GEN-20261219-00018 close {Account}"] = () => OfAccount(18, StepKind.Close),
        [$"GEN-20261219-00019 close-paid {Account}"] = () => OfAccount(19, StepKind.ClosePaid),
        [$"GEN-20261219-00020 post-interest {Account}"] = () => OfAccount(20, StepKind.PostInterest),
        ["GEN-20261219-00021 tax-number C000001 49-091-850"] = () => Of(21, StepKind.TaxNumber),
        ["GEN-20261219-99999 tax-number C000123 applied for C000123"] = () => Of(99999, StepKind.TaxNumber),
    };

    private static IEnumerable<string> Lines => Steps.Keys;

    [TestCaseSource(nameof(Lines))]
    public void Each_form_of_a_line_gives_its_step(string line) => Assert.That(Read(line), Is.EqualTo(Steps[line]()));

    [Test]
    public void A_step_says_when_it_is_booked_and_what_date_it_is_dated()
    {
        var dated = Read($"GEN-20261219-00010 deposit {Account} 1.00 NZD dated 2026-12-01");
        var plain = Read($"GEN-20261219-00008 deposit {Account} 1.00 NZD");

        Assert.That(dated, Is.Not.Null);
        Assert.That(plain, Is.Not.Null);
        Assert.That((dated!.BookedOn, dated.ValueDate), Is.EqualTo((BusinessDate.Of(2026, 12, 19), BusinessDate.Of(2026, 12, 1))));
        Assert.That((plain!.BookedOn, plain.ValueDate), Is.EqualTo((BusinessDate.Of(2026, 12, 19), BusinessDate.Of(2026, 12, 19))));
        Assert.That(plain.Reference.ToString(), Is.EqualTo("GEN-20261219-00008"));
    }

    [TestCase("")]
    [TestCase("GEN-20261219-00001")]
    [TestCase("GEN-20261219-00001 transfer 99-0001-0000037-000 1.00 NZD", TestName = "{m}(another kind)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00 NZD more", TestName = "{m}(a word too many)")]
    [TestCase("GEN-20261219-00001 close 99-0001-0000037-000 more", TestName = "{m}(a word too many behind a closing)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00", TestName = "{m}(a word too few)")]
    [TestCase("GEN-20261219-00001  deposit 99-0001-0000037-000 1.00 NZD", TestName = "{m}(two spaces)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00 NZD ", TestName = "{m}(a space at the end)")]
    [TestCase("GEN-20261219-1 deposit 99-0001-0000037-000 1.00 NZD", TestName = "{m}(a short number in the reference)")]
    [TestCase("GEN-20261219-00000 deposit 99-0001-0000037-000 1.00 NZD", TestName = "{m}(the number zero in the reference)")]
    [TestCase("GEN-20261319-00001 deposit 99-0001-0000037-000 1.00 NZD", TestName = "{m}(no date in the reference)")]
    [TestCase("gen-20261219-00001 deposit 99-0001-0000037-000 1.00 NZD", TestName = "{m}(a reference in small letters)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000038-000 1.00 NZD", TestName = "{m}(no account number)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.005 NZD", TestName = "{m}(three decimal places)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1 NZD", TestName = "{m}(no decimal places)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1,000.00 NZD", TestName = "{m}(a sign for thousands)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 0.00 NZD", TestName = "{m}(an amount of zero)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 -1.00 NZD", TestName = "{m}(an amount below zero)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00 XYZ", TestName = "{m}(no currency)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00 NZD dated 2026-12-19", TestName = "{m}(dated the day on which it is booked)")]
    [TestCase("GEN-20261219-00001 deposit 99-0001-0000037-000 1.00 NZD dated 1/12/2026", TestName = "{m}(dated no date)")]
    [TestCase("GEN-20261219-00001 hold 99-0001-0000037-000 1.00 NZD dated 2026-12-01", TestName = "{m}(a dated hold)")]
    [TestCase("GEN-20261219-00001 release 99-0001-0000037-000 hold-8", TestName = "{m}(a release that names no step)")]
    [TestCase("GEN-20261219-00001 block 99-0001-0000037-000 everything", TestName = "{m}(another word of a block)")]
    [TestCase("GEN-20261219-00001 open-customer C1 person David White", TestName = "{m}(no customer number)")]
    [TestCase("GEN-20261219-00001 open-customer C000001 trust Demo Trust", TestName = "{m}(another kind of customer)")]
    [TestCase("GEN-20261219-00001 open-customer C000001 person", TestName = "{m}(a customer with no name)")]
    [TestCase("GEN-20261219-00001 tax-number C000001", TestName = "{m}(no tax number)")]
    [TestCase("GEN-20261219-00001 change-rate SNZD high", TestName = "{m}(no rate)")]
    public void A_line_in_no_form_of_a_plan_gives_none(string line) => Assert.That(Read(line), Is.Null);
}
