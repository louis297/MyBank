namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R25, R26: which accounts of a bank with dirty data get a balance that Fineract never makes.</summary>
public sealed class ImpossibleStateTests
{
    private static readonly DateOnly First = new(2026, 11, 1);
    private static readonly DateOnly Date35 = First.AddDays(34);

    [Test]
    public void In_a_bank_of_2000_customers_1_to_3_and_a_half_in_a_hundred_accounts_with_no_fate_are_below_zero_and_as_many_have_a_fraction()
    {
        var could = Banks.StepsOf(Banks.Large).Where(item => item.Date <= Date35 && item.Step.Kind == StepKind.OpenAccount).Select(item => item.Step.Account!)
            .Where(account => !account.Corporate && account.InUse && account.Fate == Fate.None).Select(account => account.Number.ToString()).ToHashSet();
        var states = ImpossibleState.Of(Banks.Large, Date35);

        Assert.That(states.Count(state => state.Kind == DirtyKind.BelowZero) * 100.0 / could.Count, Is.InRange(1.0, 3.5));
        Assert.That(states.Count(state => state.Kind == DirtyKind.Fraction) * 100.0 / could.Count, Is.InRange(1.0, 3.5));
        var numbers = states.Select(state => state.Account.Number.ToString()).ToArray();
        Assert.That(numbers, Is.Unique.And.SubsetOf(could));
        Assert.That(numbers, Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
    }

    [Test]
    public void An_amount_is_from_a_cent_to_500_below_zero_and_a_fraction_is_one_digit_in_the_third_decimal_place()
    {
        var states = ImpossibleState.Of(Banks.Large, Date35);

        Assert.That(states, Is.Not.Empty);
        foreach (var state in states)
        {
            if (state.Kind == DirtyKind.BelowZero)
            {
                Assert.That(state.Value, Is.InRange(-500.00m, -0.01m));
                Assert.That(state.Value * 100m % 1m, Is.Zero);
            }
            else
            {
                Assert.That(state.Kind, Is.EqualTo(DirtyKind.Fraction));
                Assert.That(state.Value * 1000m, Is.InRange(1m, 9m));
                Assert.That(state.Value * 1000m % 1m, Is.Zero);
            }
        }
    }

    [Test]
    public void The_states_as_at_an_earlier_date_are_among_those_of_a_later_one()
    {
        var earlier = ImpossibleState.Of(Banks.Large, First.AddDays(19));
        var later = ImpossibleState.Of(Banks.Large, Date35);

        Assert.That(earlier, Is.Not.Empty.And.SubsetOf(later));
        Assert.That(later, Has.Count.GreaterThan(earlier.Count));
    }

    [Test]
    public void A_bank_without_dirty_data_has_none() => Assert.That(ImpossibleState.Of(BankInput.Default, Date35), Is.Empty);
}
