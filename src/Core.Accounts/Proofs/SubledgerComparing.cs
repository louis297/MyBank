using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>
/// The comparison of the subledger with the GL (CL6 R7 and R8, PE5 R8, MG3 R18, ADR 0008 points 36 and 40). It takes no lock and changes nothing, and is
/// answered whatever the state of the business date. It is of the books as they stand: there is no kept balance for a past date. What it
/// needs of the ledger it reads through the ledger, in the same picture as its own tables.
/// </summary>
public sealed class SubledgerComparing(ModuleTransactions transactions, TrialBalanceReading trialBalances, AccountTotalsReading totals)
{
    /// <summary>The comparison in a picture of its own.</summary>
    public Task<SubledgerComparison> Compare(CancellationToken cancellationToken) => transactions.Picture(Compare, cancellationToken);

    /// <summary>The comparison in a picture of its caller, as part of it.</summary>
    public async Task<SubledgerComparison> Compare(ModuleTransaction picture, CancellationToken cancellationToken) =>
        await Compare(picture, await trialBalances.AsTheBooksStand(picture, cancellationToken), cancellationToken);

    /// <summary>The comparison with a trial balance that was read in the same picture.</summary>
    internal async Task<SubledgerComparison> Compare(ModuleTransaction picture, TrialBalance trialBalance, CancellationToken cancellationToken)
    {
        var lines = (await totals.Read(picture, cancellationToken)).ToLookup(its => its.Account);
        await using var context = picture.AccountsContext();
        var accounts = (await context.Accounts.AsNoTracking()
                .LeftJoin(context.AccountBalances.AsNoTracking(), account => account.AccountId, balance => balance.AccountId, (account, balance) => new { Account = account, Balance = balance })
                .ToListAsync(cancellationToken))
            .ConvertAll(row => (Account: row.Account.ToAPosting(), Balance: row.Balance?.Balance()));
        var holds = (await context.Holds.AsNoTracking().Where(row => !context.HoldReleases.Any(release => release.HoldId == row.HoldId)).ToListAsync(cancellationToken))
            .ToLookup(row => row.AccountId, row => row.Amount);
        var changes = await context.AccountStateChanges
            .Where(row => !context.AccountStateChanges.Any(later => later.AccountId == row.AccountId && later.AccountStateChangeId > row.AccountStateChangeId))
            .ToDictionaryAsync(row => row.AccountId, row => row.ToState, cancellationToken);
        var openings = await context.AccountStateChanges
            .Where(row => row.ToState == AccountState.Open)
            .Where(row => !context.AccountStateChanges.Any(
                later => later.AccountId == row.AccountId && later.ToState == AccountState.Open && later.AccountStateChangeId > row.AccountStateChangeId))
            .ToDictionaryAsync(row => row.AccountId, row => row.ChangedOn, cancellationToken);
        var takenOn = await context.AccountsTakenOn.ToDictionaryAsync(row => row.AccountId, row => row.UnusedSince, cancellationToken);
        var freezes = (await context.AccountFreezes
                .Where(row => !context.AccountFreezeLifts.Any(lift => lift.AccountFreezeId == row.AccountFreezeId))
                .Select(row => new { row.AccountId, row.AccountFreezeId })
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.AccountId, row => AccountFreezeId.Of(row.AccountFreezeId));

        var differing = accounts
            .Select(its => Compared(its.Account, its.Balance, RecordsOf(its.Account)))
            .Concat(lines.Select(its => its.Key).Except(accounts.Select(its => its.Account.Id)).Select(id => OfNoAccount(id, [.. lines[id]])))
            .Where(its => its.Differences.Count > 0)
            .OrderBy(its => its.Id.Value)
            .ToList();
        var under = accounts.ToLookup(its => its.Account.GlAccount);
        return new SubledgerComparison(
            [
                .. trialBalance.Currencies
                    .SelectMany(currency => currency.Rows)
                    .Where(row => row.Content.HasSubledger)
                    .OrderBy(row => row.Number.Value, StringComparer.Ordinal)
                    .Select(row => new GlAccountComparison(
                        row.Number,
                        under[row.Number].Count(),
                        under[row.Number].Aggregate(Money.Zero(row.Content.Currency), (sum, its) => its.Balance is { } balance ? sum + balance.Kept : sum),
                        row.Balance)),
            ],
            [.. differing.Take(SubledgerComparison.AtMost)],
            differing.Count);

        AccountRecords RecordsOf(PostingAccount account) => new(
            account.GlAccount,
            account.Currency,
            [.. lines[account.Id]],
            holds[account.Id.Value].Aggregate(Money.Zero(account.Currency), (sum, money) => sum + money),
            changes.TryGetValue(account.Id.Value, out var state) ? state : null,
            [.. freezes[account.Id.Value]],
            account.OpenedOn,
            openings.TryGetValue(account.Id.Value, out var madeOpen) ? madeOpen : null,
            takenOn.TryGetValue(account.Id.Value, out var brought) ? brought : null);
    }

    private static DifferingAccount Compared(PostingAccount account, AccountBalance? balance, AccountRecords records) => new(
        account.Id,
        account.Number,
        account.GlAccount,
        AccountRecords.Differences(balance, records),
        balance is null ? null : new ComparedFigures(balance.Kept, records.LinesBalance, balance.OnHold, records.HoldsInPlace, balance.UnusedSince, records.UnusedSince));

    /// <summary>An account id that lines name and no account has.</summary>
    private static DifferingAccount OfNoAccount(AccountId id, IReadOnlyList<AccountTotal> lines) =>
        new(id, Number: null, lines[0].GlAccount, AccountRecords.Differences(row: null, records: null), Figures: null);
}
