using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What making dormant the accounts of a business date gave (PE5 R10).</summary>
public abstract record MakeDormantOutcome
{
    private MakeDormantOutcome()
    {
    }

    /// <summary>Every account that was due on the date is dormant.</summary>
    /// <param name="Count">The number of the changes of state that EOD made for the date, whichever run made them.</param>
    public sealed record MadeDormant(long Count) : MakeDormantOutcome;

    /// <summary>The date is not closing. The page that found it so wrote nothing.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : MakeDormantOutcome;

    /// <summary>The stop was signalled before every page was done. The pages that are done stay.</summary>
    public sealed record Stopped : MakeDormantOutcome;

    /// <summary>The store did not grant its locks. The pages that are done stay.</summary>
    public sealed record TryAgainLater : MakeDormantOutcome;
}

/// <summary>
/// Making dormant the accounts of a closing business date (PE5 R9 and R10): every account that is open, and that no customer has used for the dormancy
/// period of its product. It works in pages. A page is one module transaction, in which each account gets its change of state and its balance row, so the
/// books are whole between any two pages. It makes no posting. Only the dormancy step of EOD calls it.
/// </summary>
/// <remarks>
/// It can be run again for the date any number of times, and leaves what one run that was not stopped leaves. While the date is closing nobody uses an
/// account and no operator changes a state, so every run finds the same accounts due. It decides by no system time: it reads it for the rows that it writes.
/// </remarks>
public sealed class MakingDormant
{
    /// <summary>The counter of the accounts that were made dormant.</summary>
    public const string MadeDormantCounter = "mybank.core.accounts.made_dormant";

    /// <summary>How many accounts a page has at most, unless a test says otherwise.</summary>
    public const int UsualSize = 500;

    private static readonly AskedBy Eod = AskedBy.Of("eod");

    private readonly ModuleTransactions _transactions;
    private readonly ModuleContexts<AccountsDbContext> _contexts;
    private readonly ProductReading _products;
    private readonly AccountsWithProductsReading _accounts;
    private readonly TimeProvider _time;
    private readonly Counter<long> _madeDormant;
    private readonly ILogger<MakingDormant> _logger;

    public MakingDormant(
        ModuleTransactions transactions,
        ModuleContexts<AccountsDbContext> contexts,
        ProductReading products,
        AccountsWithProductsReading accounts,
        TimeProvider time,
        IMeterFactory meters,
        ILogger<MakingDormant> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_transactions, _contexts, _products, _accounts, _time, _logger) = (transactions, contexts, products, accounts, time, logger);
        _madeDormant = meters.Create(LedgerMeter.Name).CreateCounter<long>(MadeDormantCounter, description: "Accounts that EOD made dormant.");
    }

    /// <summary>How many accounts a page has at most, those that are not due among them.</summary>
    public int AccountsInAPage { get; init; } = UsualSize;

    /// <summary>Makes dormant the accounts that are due on the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public async Task<MakeDormantOutcome> MakeDormant(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        var periods = (await _products.Read(cancellationToken)).Where(its => its.DormancyPeriod is not null).ToDictionary(its => its.Code, its => its.DormancyPeriod!);
        AccountId? after = null;
        while (!stopAsked.IsCancellationRequested)
        {
            var from = after;
            var run = await _transactions.RecordOnce((transaction, token) => Page(transaction, date, periods, from, token), cancellationToken);
            if (run is not UseCaseOutcome<PageOutcome>.Done { Value: var outcome })
            {
                return new MakeDormantOutcome.TryAgainLater();
            }

            if (outcome is PageOutcome.NotClosing not)
            {
                return new MakeDormantOutcome.NotClosing(not.Reason);
            }

            var page = (PageOutcome.Worked)outcome;
            _madeDormant.Add(page.MadeDormant);
            _logger.LogDebug("A page of the accounts of the business date {BusinessDate} is done: {Count} were made dormant.", date, page.MadeDormant);
            if (page.Last is null)
            {
                return await MadeDormant(date, cancellationToken);
            }

            after = page.Last;
        }

        return new MakeDormantOutcome.Stopped();
    }

    private async Task<MakeDormantOutcome> MadeDormant(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = _contexts.Create();
        var requests = Dormancy.RequestsOf(date);
        var count = await context.AccountStateChanges.LongCountAsync(row => row.RequestId.StartsWith(requests), cancellationToken);
        _logger.LogInformation("The unused accounts of the business date {BusinessDate} are dormant: EOD made {Count} so for it.", date, count);
        return new MakeDormantOutcome.MadeDormant(count);
    }

    /// <summary>The work of a page, on the accounts after an account id, or on the first ones. It may be run again.</summary>
    private async Task<PageOutcome> Page(
        ModuleTransaction transaction, BusinessDate date, Dictionary<ProductCode, DormancyPeriod> periods, AccountId? after, CancellationToken cancellationToken)
    {
        if (await ClosingDateTaking.Take(transaction, date, cancellationToken) is TakeClosingDateOutcome.NotClosing not)
        {
            return new PageOutcome.NotClosing(not.Reason);
        }

        var read = await _accounts.Read(transaction, after, AccountsInAPage, cancellationToken);
        var due = new Dictionary<AccountId, DormancyPeriod>();
        foreach (var its in read)
        {
            if (its.Product is { } product && periods.GetValueOrDefault(product) is { } period && Dormancy.IsDue(its.State, Dormancy.DateOf(its.UnusedSince, period), date))
            {
                due.Add(its.Id, period);
            }
        }

        var written = due.Count == 0 ? 0 : await Write(transaction, date, due, cancellationToken);
        return new PageOutcome.Worked(written, read.Count < AccountsInAPage ? null : read[^1].Id);
    }

    /// <summary>Writes the change of state and the balance row of each account that is due and still open under its lock. It gives how many there were.</summary>
    private async Task<int> Write(ModuleTransaction transaction, BusinessDate date, Dictionary<AccountId, DormancyPeriod> due, CancellationToken cancellationToken)
    {
        await using var context = transaction.AccountsContext();
        var balances = await LockedBalances.Take(context, due.Keys, cancellationToken);

        // Another run may have made one dormant since the page was read.
        var open = due.Select(its => (Account: its.Key, Period: its.Value, Balance: balances.Of(its.Key))).Where(its => its.Balance.State == AccountState.Open).ToList();
        if (open.Count == 0)
        {
            return 0;
        }

        var now = _time.GetUtcNow();
        context.AccountStateChanges.AddRange(open.Select(its => new AccountStateChangeRecord
        {
            AccountId = its.Account.Value,
            FromState = its.Balance.State,
            ToState = AccountState.Dormant,
            Reason = Dormancy.ReasonOf(its.Balance.UnusedSince, its.Period).Value,
            ChangedOn = date,
            ChangedBy = Eod.Name,
            ChangedAt = now,
            RequestId = Dormancy.RequestOf(date, its.Account).Value,
        }));
        await context.SaveChangesAsync(cancellationToken);
        await balances.Become([.. open.Select(its => (its.Account, its.Balance.InState(AccountState.Dormant, date)))], cancellationToken);
        return open.Count;
    }

    private abstract record PageOutcome
    {
        /// <summary>The page is done. It has no last account when no page comes after it.</summary>
        public sealed record Worked(int MadeDormant, AccountId? Last) : PageOutcome;

        public sealed record NotClosing(NotClosingReason Reason) : PageOutcome;
    }
}
