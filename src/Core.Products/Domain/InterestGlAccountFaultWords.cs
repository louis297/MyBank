namespace MyBank.Core.Products.Domain;

/// <summary>The word for each fault of a GL account of interest or of tax, on the wire (PE2 R8, PE4 R4).</summary>
public static class InterestGlAccountFaultWords
{
    public static string Word(this InterestGlAccountFault fault) => fault switch
    {
        InterestGlAccountFault.Unknown => "unknown",
        InterestGlAccountFault.WrongCurrency => "wrongCurrency",
        InterestGlAccountFault.HasSubledger => "hasSubledger",
        InterestGlAccountFault.WrongType => "wrongType",
        InterestGlAccountFault.OtherRole => "otherRole",
        _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "It is no fault of a GL account of interest or of tax."),
    };
}
