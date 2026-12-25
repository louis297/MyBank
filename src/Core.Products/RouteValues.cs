namespace MyBank.Core.Products;

/// <summary>
/// How the operator routes of Core.Products read a value, before anything is read from the store, and what they say of one that is outside
/// its form.
/// </summary>
internal static class RouteValues
{
    public const string RequestIdField = "requestId";
    public const string ProductCodeField = "productCode";
    public const string NameField = "name";
    public const string CurrencyField = "currency";
    public const string GlAccountNumberField = "glAccountNumber";
    public const string PaysInterestField = "paysInterest";
    public const string DayCountField = "dayCount";
    public const string TiersField = "tiers";
    public const string HoldsFromDateField = "holdsFromDate";
    public const string BusinessDateField = "businessDate";
}
