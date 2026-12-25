using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest;

/// <summary>What a page of the work of a close did.</summary>
/// <param name="Written">How many rows it wrote.</param>
/// <param name="Last">Its last account, or null when no page comes after it.</param>
internal sealed record PageDone(int Written, AccountId? Last);

/// <summary>What going through the accounts gave.</summary>
internal abstract record PagesOutcome
{
    private PagesOutcome()
    {
    }

    /// <summary>Every page is done.</summary>
    public sealed record Done : PagesOutcome;

    /// <summary>The date is not closing. The page that found it so did no work.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : PagesOutcome;

    /// <summary>The stop was signalled before every page was done.</summary>
    public sealed record Stopped : PagesOutcome;

    /// <summary>The store did not grant a page its locks.</summary>
    public sealed record TryAgainLater : PagesOutcome;
}

/// <summary>
/// How the work of a closing business date goes over accounts (PE2 R20 and R23, PE6 R14): in pages, in ascending order of the account ids. Each page is one
/// module transaction that takes the closing date first, so no page works for a date that is not closing.
/// </summary>
internal static class ClosingPages
{
    /// <summary>Goes through the pages, from the first.</summary>
    /// <param name="transactions">What runs the transaction of a page.</param>
    /// <param name="date">The business date, which is closing.</param>
    /// <param name="page">The work of a page, in its transaction, on the accounts after an account id, or on the first ones. It may be run again.</param>
    /// <param name="done">Is told how many rows a page wrote, once it has committed.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public static async Task<PagesOutcome> GoThrough(
        this ModuleTransactions transactions,
        BusinessDate date,
        Func<ModuleTransaction, AccountId?, CancellationToken, Task<PageDone>> page,
        Action<int> done,
        CancellationToken stopAsked,
        CancellationToken cancellationToken)
    {
        AccountId? after = null;
        while (!stopAsked.IsCancellationRequested)
        {
            var from = after;
            var run = await transactions.RecordOnce((transaction, token) => Page(transaction, from, token), cancellationToken);
            if (run is not UseCaseOutcome<PageOutcome>.Done { Value: var outcome })
            {
                return new PagesOutcome.TryAgainLater();
            }

            if (outcome is PageOutcome.NotClosing not)
            {
                return new PagesOutcome.NotClosing(not.Reason);
            }

            var its = ((PageOutcome.Worked)outcome).Page;
            done(its.Written);
            if (its.Last is null)
            {
                return new PagesOutcome.Done();
            }

            after = its.Last;
        }

        return new PagesOutcome.Stopped();

        async Task<PageOutcome> Page(ModuleTransaction transaction, AccountId? from, CancellationToken token) =>
            await ClosingDateTaking.Take(transaction, date, token) is TakeClosingDateOutcome.NotClosing not
                ? new PageOutcome.NotClosing(not.Reason)
                : new PageOutcome.Worked(await page(transaction, from, token));
    }

    private abstract record PageOutcome
    {
        public sealed record Worked(PageDone Page) : PageOutcome;

        public sealed record NotClosing(NotClosingReason Reason) : PageOutcome;
    }
}
