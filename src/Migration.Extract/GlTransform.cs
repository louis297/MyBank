using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R30 and R38: the balances that the GL accounts of the new core bring by themselves, and what holds the accounts that are
/// brought to the legacy bank's GL.
/// </summary>
internal static class GlTransform
{
    /// <summary>
    /// The balance of each GL account that holds one and that no account stands under, and of the liability that CR3 left the bank
    /// with. It comes after the accounts: their balances, and what CR3 left out, are set against the GL.
    /// </summary>
    public static IReadOnlyList<GlBalance> Of(ExtractAsRead extract, IReadOnlyList<BroughtAccount> accounts, WhatWasDone done)
    {
        var brought = extract.Records[DataFile.GlAccounts].Select(account => Bring(account, done)).OfType<GlBalance>().ToList();

        // R7: when an account or a GL account has a stop, the sums say nothing more.
        if (done.Stops.Count == 0)
        {
            HoldToTheGl(extract, accounts, done);
        }

        return [.. brought, .. MappingCurrency.All.Where(currency => done.SumOf(3, currency) != 0).Select(currency => Mapping.OfClosedAccounts(currency, done.SumOf(3, currency)))];
    }

    private static GlBalance? Bring(ReadRecord account, WhatWasDone done)
    {
        var (code, type, balance) = (account.Text("glCode"), account.Text("type"), account.Figure("runningBalance"));
        if (Mapping.GlAccounts.FirstOrDefault(row => row.Code == code) is not { Becomes: { } becomes } row)
        {
            if (balance != 0)
            {
                done.Stop("gl-account-unknown", code, ReadAmount.Plain(balance));
            }

            return null;
        }

        if (type != LegacyCodes.GlTypeStart + becomes.Type)
        {
            done.Stop("gl-type-not-as-mapped", code, type);
        }

        if (!MappingCurrency.IsInMinorUnits(balance))
        {
            done.Stop("gl-balance-fraction", code, ReadAmount.Plain(balance));
        }

        return balance != 0 && becomes.BringsItsBalance ? new GlBalance(becomes.Number, becomes.Type, row.Currency.Code, balance) : null;
    }

    /// <summary>
    /// MG2 R38: the balances that are brought in a currency, with what CR3 left out, are the balance of the legacy bank's GL account
    /// for them. Otherwise the migration transit account would not come to zero, and no rule would say why.
    /// </summary>
    private static void HoldToTheGl(ExtractAsRead extract, IReadOnlyList<BroughtAccount> accounts, WhatWasDone done)
    {
        foreach (var currency in MappingCurrency.All)
        {
            var code = Mapping.DepositsOf(currency.Code);
            var (sum, leftOut) = (accounts.Where(account => account.Currency == currency.Code).Sum(account => account.Balance), done.SumOf(3, currency));
            var balance = extract.Records[DataFile.GlAccounts].FirstOrDefault(account => account.Text("glCode") == code)?.Figure("runningBalance") ?? 0;
            if (sum + leftOut != balance)
            {
                done.Stop("accounts-not-gl", code, ReadAmount.Plain(sum), ReadAmount.Plain(leftOut), ReadAmount.Plain(balance));
            }
        }
    }
}
