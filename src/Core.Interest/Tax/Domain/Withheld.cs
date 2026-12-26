using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>What is withheld from the money of one interest payment (PE4 R8, R15): how it is taxed, and the tax, which is zero or above.</summary>
public sealed record Withheld
{
    private Withheld(TaxTreatment treatment, Money tax) => (Treatment, Rate, Tax) = (treatment.Treatment, treatment.Rate, tax);

    public Treatment Treatment { get; }

    /// <summary>The rate, or null when the customer is exempt.</summary>
    public TaxRate? Rate { get; }

    /// <summary>The tax. Zero when the customer is exempt, and when the rule rounds it to zero.</summary>
    public Money Tax { get; }

    /// <summary>
    /// Asks the tax rule how the customer is taxed, and what the tax of the interest is. The rule is held to three things, whichever it is: its tax is in the
    /// currency of the interest, is not below zero, and is not more than the interest. Throws when it breaks one.
    /// </summary>
    /// <param name="interest">The money of the interest payment. Above zero.</param>
    /// <param name="kind">What the customer of the account is.</param>
    /// <param name="taxData">The tax data of the customer that holds on the date, or null when none does.</param>
    /// <param name="date">The business date of the interest payment.</param>
    /// <param name="rule">The tax rule.</param>
    public static Withheld From(Money interest, CustomerKind kind, TaxData? taxData, BusinessDate date, ITaxRule rule)
    {
        ArgumentNullException.ThrowIfNull(interest);
        ArgumentNullException.ThrowIfNull(rule);
        if (interest <= Money.Zero(interest.Currency))
        {
            throw new ArgumentException("Tax is withheld from interest above zero.", nameof(interest));
        }

        var its = rule.Treat(kind, taxData, date);
        if (its.Rate is not { } rate)
        {
            return new Withheld(its, Money.Zero(interest.Currency));
        }

        var tax = rule.TaxOf(interest, rate);
        return tax.Currency.Equals(interest.Currency) && tax >= Money.Zero(interest.Currency) && tax <= interest
            ? new Withheld(its, tax)
            : throw new InvalidOperationException($"The tax rule {rule.Word} gave a tax that is in another currency than the interest, below zero, or more than the interest.");
    }
}
