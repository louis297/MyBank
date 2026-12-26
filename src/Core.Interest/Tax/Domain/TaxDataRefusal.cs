using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>Why tax data is not set (PE4 R13): a reason of the bank's business. A refusal writes nothing, so it uses up no request id and no number.</summary>
public abstract record TaxDataRefusal
{
    private TaxDataRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>No customer has the customer number.</summary>
    public sealed record UnknownCustomer() : TaxDataRefusal("unknownCustomer");

    /// <summary>The date from which it is to hold is before the business date, which is given.</summary>
    public sealed record BeforeBusinessDate(BusinessDate BusinessDate) : TaxDataRefusal("beforeBusinessDate");

    /// <summary>The tax rule says that a customer of this kind may not have this tax data from this date, with a word of its own.</summary>
    public sealed record NotAllowed(string RuleReason) : TaxDataRefusal("taxDataNotAllowed");
}
