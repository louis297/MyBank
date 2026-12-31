using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>What the records say of an account (CL6 R8, PE5 R8): what its balance row is held against.</summary>
/// <param name="StandsUnder">The GL account that the account stands under.</param>
/// <param name="Currency">The currency of the account.</param>
/// <param name="Lines">The lines that name it, added up for each GL account against which they are.</param>
/// <param name="HoldsInPlace">The sum of the money of its holds that have no release, in its currency.</param>
/// <param name="LastChangeTo">The state to which its last change of state went, or null when it has none.</param>
/// <param name="FreezesInPlace">Its account freezes that have no lifting. By code it has one at most.</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="LastMadeOpenOn">The business date of its last change of state that went to open, or null when it has none.</param>
/// <param name="BroughtUnusedSince">The day since which it was unused where it was kept before, by its take-on record, or null for one that the core opened (MG3 R18).</param>
public sealed record AccountRecords(
    GlAccountNumber StandsUnder,
    Currency Currency,
    IReadOnlyList<AccountTotal> Lines,
    Money HoldsInPlace,
    AccountState? LastChangeTo,
    IReadOnlyList<AccountFreezeId> FreezesInPlace,
    BusinessDate OpenedOn,
    BusinessDate? LastMadeOpenOn,
    BusinessDate? BroughtUnusedSince)
{
    /// <summary>
    /// The credits less the debits of the lines that name the account, and zero when none does. A line in another currency is against another
    /// GL account than the account's own, and is not in it: no figure adds amounts of two currencies.
    /// </summary>
    public Money LinesBalance => Lines
        .Where(its => its.Credits.Currency == Currency)
        .Aggregate(Money.Zero(Currency), (sum, its) => sum + its.Credits - its.Debits);

    /// <summary>
    /// The date since which the account is unused, by the records (PE5 R5 and R8): the latest of its opening date, its last movement date in the ledger and
    /// the date of its last change to open. The day that an account brought stands in the place of its opening date (MG3 R18).
    /// </summary>
    public BusinessDate UnusedSince => Lines.Select(its => its.LastMovementOn).Append(LastMadeOpenOn).Append(BroughtUnusedSince ?? OpenedOn).OfType<BusinessDate>().Max();

    /// <summary>By what the account differs, in the order of the things, and empty when its balance row says what its records say.</summary>
    /// <param name="row">What its balance row says, or null when it has none.</param>
    /// <param name="records">What the records say, or null when no account has the account id.</param>
    public static IReadOnlyList<AccountDifference> Differences(AccountBalance? row, AccountRecords? records)
    {
        if (records is null)
        {
            return [AccountDifference.NoAccount];
        }

        return row is null ? [AccountDifference.NoBalanceRow] : [.. records.DifferencesFrom(row)];
    }

    private IEnumerable<AccountDifference> DifferencesFrom(AccountBalance row)
    {
        if (Lines.Any(its => its.GlAccount != StandsUnder))
        {
            yield return AccountDifference.GlAccount;
        }

        if (Lines.Sum(its => its.Lines) != row.LastLineNumber || Lines.Select(its => its.LastLineNumber.Value).DefaultIfEmpty().Max() != row.LastLineNumber)
        {
            yield return AccountDifference.LineNumbers;
        }

        if (row.Kept != LinesBalance)
        {
            yield return AccountDifference.KeptBalance;
        }

        if (row.OnHold != HoldsInPlace)
        {
            yield return AccountDifference.AmountOnHold;
        }

        if (row.State != (LastChangeTo ?? AccountState.Open))
        {
            yield return AccountDifference.AccountState;
        }

        AccountFreezeId[] named = row.Freeze is { } freeze ? [freeze.Id] : [];
        if (!FreezesInPlace.SequenceEqual(named))
        {
            yield return AccountDifference.AccountFreeze;
        }

        if (row.UnusedSince != UnusedSince)
        {
            yield return AccountDifference.UnusedSince;
        }
    }
}
