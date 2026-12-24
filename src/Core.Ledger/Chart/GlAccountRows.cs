using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Ledger.Chart;

/// <summary>A row of the chart as the ledger's own types.</summary>
internal static class GlAccountRows
{
    public static GlAccountContent Content(this GlAccountRecord row) => new(GlAccountName.Of(row.Name), row.GlAccountType, row.Currency, row.HasSubledger);

    public static GlAccount GlAccount(this GlAccountRecord row) =>
        new(GlAccountNumber.Of(row.GlAccountNumber), row.Content(), row.OpenedOn, row.OpenedBy, row.OpenedAt);
}
