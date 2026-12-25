using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest;

/// <summary>An account that earns interest, and by what it does on the business date.</summary>
internal sealed record EarningAccount(AccountWithProduct Account, InterestOnDate Interest)
{
    public AccountId Id => Account.Id;

    /// <summary>The GL accounts of interest of its product.</summary>
    public InterestGlAccounts GlAccounts => Interest.GlAccounts!;
}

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
/// How the work of a closing business date goes over the accounts that earn interest (PE2 R20 and R23): in pages, in ascending order of the account ids.
/// Each page is one module transaction that takes the closing date first, so no page works for a date that is not closing.
/// </summary>
internal sealed class EarningPages(ModuleTransactions transactions, RatesReading rates, AccountsWithProductsReading accounts)
{
    /// <summary>How many accounts a page has at most, unless a test says otherwise.</summary>
    public const int UsualSize = 500;

    /// <summary>Goes through the accounts.</summary>
    /// <param name="date">The business date, which is closing.</param>
    /// <param name="size">How many accounts a page has at most, those that earn no interest among them.</param>
    /// <param name="work">The work of a page, in its transaction, on those of its accounts that earn interest. It gives how many rows it wrote, and may be run again.</param>
    /// <param name="done">Is told that number once the page has committed.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public async Task<PagesOutcome> GoThrough(
        BusinessDate date,
        int size,
        Func<ModuleTransaction, IReadOnlyList<EarningAccount>, CancellationToken, Task<int>> work,
        Action<int> done,
        CancellationToken stopAsked,
        CancellationToken cancellationToken)
    {
        var earning = (await rates.Read(date, cancellationToken)).Where(its => its.Interest?.GlAccounts is not null).ToDictionary(its => its.Product, its => its.Interest!);
        AccountId? after = null;
        while (!stopAsked.IsCancellationRequested)
        {
            var from = after;
            var run = await transactions.RecordOnce((transaction, token) => Page(transaction, from, token), cancellationToken);
            if (run is not UseCaseOutcome<PageOutcome>.Done { Value: var page })
            {
                return new PagesOutcome.TryAgainLater();
            }

            if (page is PageOutcome.NotClosing not)
            {
                return new PagesOutcome.NotClosing(not.Reason);
            }

            var worked = (PageOutcome.Worked)page;
            done(worked.Written);
            if (worked.Last is null)
            {
                return new PagesOutcome.Done();
            }

            after = worked.Last;
        }

        return new PagesOutcome.Stopped();

        async Task<PageOutcome> Page(ModuleTransaction transaction, AccountId? from, CancellationToken token)
        {
            if (await ClosingDateTaking.Take(transaction, date, token) is TakeClosingDateOutcome.NotClosing not)
            {
                return new PageOutcome.NotClosing(not.Reason);
            }

            var read = await accounts.Read(transaction, from, size, token);
            var written = await work(transaction, [.. Earning(read, earning)], token);
            return new PageOutcome.Worked(written, read.Count < size ? null : read[^1].Id);
        }
    }

    private static IEnumerable<EarningAccount> Earning(IEnumerable<AccountWithProduct> read, Dictionary<ProductCode, InterestOnDate> earning)
    {
        foreach (var account in read)
        {
            var interest = account.Product is { } product ? earning.GetValueOrDefault(product) : null;
            if (EarningInterest.Is(interest?.GlAccounts, account.State))
            {
                yield return new EarningAccount(account, interest!);
            }
        }
    }

    private abstract record PageOutcome
    {
        /// <param name="Written">How many rows its work wrote.</param>
        /// <param name="Last">Its last account, or null when no page comes after it.</param>
        public sealed record Worked(int Written, AccountId? Last) : PageOutcome;

        public sealed record NotClosing(NotClosingReason Reason) : PageOutcome;
    }
}
