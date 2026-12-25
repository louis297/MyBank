using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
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

/// <summary>The products under which an account earns interest on a business date: those that pay it and name the GL accounts of it.</summary>
internal sealed class EarningProducts
{
    private readonly Dictionary<ProductCode, InterestOnDate> _interestOf;

    private EarningProducts(Dictionary<ProductCode, InterestOnDate> interestOf) => _interestOf = interestOf;

    /// <summary>Reads them.</summary>
    public static async Task<EarningProducts> On(RatesReading rates, BusinessDate date, CancellationToken cancellationToken) =>
        new((await rates.Read(date, cancellationToken)).Where(its => its.Interest?.GlAccounts is not null).ToDictionary(its => its.Product, its => its.Interest!));

    /// <summary>Those of the accounts that earn interest, in the order in which they are given.</summary>
    public IEnumerable<EarningAccount> Among(IEnumerable<AccountWithProduct> accounts)
    {
        foreach (var account in accounts)
        {
            var interest = account.Product is { } product ? _interestOf.GetValueOrDefault(product) : null;
            if (EarningInterest.Is(interest?.GlAccounts, account.State))
            {
                yield return new EarningAccount(account, interest!);
            }
        }
    }
}

/// <summary>How the work of a closing business date goes over every account that earns interest (PE2 R20 and R23), in the pages of <see cref="ClosingPages"/>.</summary>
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
        var earning = await EarningProducts.On(rates, date, cancellationToken);
        return await transactions.GoThrough(date, Page, done, stopAsked, cancellationToken);

        async Task<PageDone> Page(ModuleTransaction transaction, AccountId? after, CancellationToken token)
        {
            var read = await accounts.Read(transaction, after, size, token);
            var written = await work(transaction, [.. earning.Among(read)], token);
            return new PageDone(written, read.Count < size ? null : read[^1].Id);
        }
    }
}
