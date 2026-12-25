namespace MyBank.Core.Products.Domain;

/// <summary>The word for each fault of a GL account of interest, on the wire (PE2 R8).</summary>
public static class InterestGlAccountFaultWords
{
    public static string Word(this InterestGlAccountFault fault) => fault switch
    {
        InterestGlAccountFault.Unknown => "unknown",
        InterestGlAccountFault.WrongCurrency => "wrongCurrency",
        InterestGlAccountFault.HasSubledger => "hasSubledger",
        InterestGlAccountFault.WrongType => "wrongType",
        _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "It is no fault of a GL account of interest."),
    };
}
