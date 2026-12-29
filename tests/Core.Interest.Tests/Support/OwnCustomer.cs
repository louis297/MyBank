using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A customer as a test keeps it: what it gave the bank for the tax office, and how it is taxed by that.</summary>
internal sealed class OwnCustomer(CustomerNumber number, CustomerKind kind)
{
    public CustomerNumber Number => number;

    public CustomerKind Kind => kind;

    /// <summary>Its tax data in the order of the numbers: from which day it holds, and how the customer is taxed by it, in hundredths of a percent.</summary>
    public List<(int From, string Treatment, long? Rate)> TaxData { get; } = [];

    /// <summary>How it is taxed on a day: by which tax data record, how, and at which rate. The latest date that has come decides, and of two records from one date the one that was set last.</summary>
    public (int? Record, string Treatment, long? Rate) TaxedOn(int day)
    {
        var (record, treatment, rate) = ((int?)null, "noTaxNumber", (long?)4_500);
        var from = 0;
        for (var at = 0; at < TaxData.Count; at++)
        {
            if (TaxData[at].From <= day && TaxData[at].From >= from)
            {
                (from, record, treatment, rate) = (TaxData[at].From, at + 1, TaxData[at].Treatment, TaxData[at].Rate);
            }
        }

        return (record, treatment, rate);
    }
}
