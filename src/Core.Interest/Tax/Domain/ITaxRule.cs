using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// The tax rule (PE4 R8, ADR 0009 point 38): the one piece of code that knows a tax law. Nothing else knows a rate of a tax, a customer kind that a tax decides
/// by, the form of a tax number, or the mode by which a tax is rounded. A core has one, which is the one that it is composed with, whatever the currency of the
/// interest. A rule reads nothing and keeps nothing.
/// </summary>
public interface ITaxRule
{
    /// <summary>The word that a log entry and a read name the rule by: 1 to 20 letters and digits.</summary>
    string Word { get; }

    /// <summary>The tax number that the text spells, or null when it spells none.</summary>
    TaxNumber? Read(string? text);

    /// <summary>Why a customer may not have this tax data, in a word of the rule's own, or null when it may.</summary>
    /// <param name="kind">What the customer is.</param>
    /// <param name="taxData">The tax data.</param>
    /// <param name="from">The business date from which it is to hold.</param>
    string? ReasonToRefuse(CustomerKind kind, TaxData taxData, BusinessDate from);

    /// <summary>How interest that is paid to the customer on the date is taxed, and at which rate.</summary>
    /// <param name="kind">What the customer is.</param>
    /// <param name="taxData">The tax data that holds, or null when none does.</param>
    /// <param name="date">The business date.</param>
    TaxTreatment Treat(CustomerKind kind, TaxData? taxData, BusinessDate date);

    /// <summary>The tax of the money of one interest payment, which is above zero, at the rate. It is rounded, by a mode that the rule names.</summary>
    Money TaxOf(Money interest, TaxRate rate);
}
