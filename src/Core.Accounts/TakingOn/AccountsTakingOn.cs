using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.TakingOn;

/// <summary>What the taking on of one account gave (MG3 R19).</summary>
public abstract record AccountTakingOnAnswer
{
    private AccountTakingOnAnswer()
    {
    }

    /// <summary>The core has the account from now on, when the transaction of the caller commits.</summary>
    /// <param name="Id">The account id that the core gave it.</param>
    /// <param name="Product">The product that it runs under.</param>
    /// <param name="Currency">Its currency, which the product gave it.</param>
    public sealed record TakenOn(AccountId Id, ProductCode Product, Currency Currency) : AccountTakingOnAnswer;

    /// <summary>The account was taken on with the same before (R25), whatever has become of it since. Nothing changed.</summary>
    /// <param name="Id">Its account id, by which the caller compares what it keeps itself.</param>
    public sealed record AlreadyTakenOn(AccountId Id) : AccountTakingOnAnswer;

    /// <summary>It is refused. Nothing of it was written.</summary>
    public sealed record Refused(AccountTakingOnRefusal Reason) : AccountTakingOnAnswer;
}

/// <summary>What the operation that takes accounts on gave (MG3 R19).</summary>
public abstract record AccountsTakingOnOutcome
{
    private AccountsTakingOnOutcome()
    {
    }

    /// <summary>Each account has its answer, in the order in which they were given.</summary>
    public sealed record Answered(IReadOnlyList<AccountTakingOnAnswer> Answers) : AccountsTakingOnOutcome;

    /// <summary>
    /// The core is not taking business, or stopped to while the page was written: on the real calendar the business date may come to its end between two accounts. The
    /// caller lets nothing of its transaction stay.
    /// </summary>
    public sealed record NotTakingBusiness(NotTakingBusinessReason Reason) : AccountsTakingOnOutcome;
}

/// <summary>
/// The operation that takes accounts on (MG3 R19): accounts that were kept elsewhere before, each with its number and with what it brings. It works in the module
/// transaction of its caller, commits nothing, rolls nothing back and logs nothing. Only Core.Interest calls it: a caller that went past Core.Interest would take
/// an account on without its opening accrued interest.
/// </summary>
/// <remarks>
/// The answer of one account does not stop the next. The caller is run by <see cref="ModuleTransactions.RecordOnce{T}"/>, as whoever calls the posting engine is.
/// </remarks>
public sealed class AccountsTakingOn(
    BusinessDateTaking taking, PostingEngine engine, PostingReading postings, ChartReading chart, ProductReading products, IAccountNumberRule rule, TimeProvider time)
{
    /// <summary>Takes the accounts on. Throws when the day as at is not the day before the business date, which the caller looks for first (R6).</summary>
    /// <param name="transaction">The module transaction of the caller.</param>
    /// <param name="batch">The batch that brings them.</param>
    /// <param name="asAt">The day at whose close they were as they are brought.</param>
    /// <param name="migrationTransit">The migration transit accounts that the caller names, by their currencies.</param>
    /// <param name="accounts">The accounts.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the operation.</param>
    public async Task<AccountsTakingOnOutcome> TakeOn(
        ModuleTransaction transaction,
        BatchNumber batch,
        BusinessDate asAt,
        IReadOnlyDictionary<Currency, GlAccountNumber> migrationTransit,
        IReadOnlyList<AccountToTakeOn> accounts,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(migrationTransit);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(askedBy);
        switch (await taking.Take(transaction, cancellationToken))
        {
            case TakeBusinessDateOutcome.NotTakingBusiness not:
                return new AccountsTakingOnOutcome.NotTakingBusiness(not.Reason);
            case TakeBusinessDateOutcome.Taken { Date: var date } when !DayAsAt.IsTheDayBefore(asAt, date):
                throw new ArgumentException($"Accounts are taken on as at the day before the business date {date}, and not as at {asAt}.", nameof(asAt));
        }

        await using var context = transaction.AccountsContext();
        var numbers = accounts.Select(account => account.Number.Value).ToList();
        var there = await context.Accounts.AsNoTracking().Where(row => numbers.Contains(row.AccountNumber)).ToDictionaryAsync(row => row.AccountNumber, cancellationToken);
        var page = new Page(
            batch,
            asAt,
            askedBy,
            time.GetUtcNow(),
            await CustomersOf(context, accounts, cancellationToken),
            (await products.Read(transaction, cancellationToken)).ToDictionary(product => product.Code),
            await GlAccountsOf(migrationTransit, cancellationToken));
        var answers = new List<AccountTakingOnAnswer>(accounts.Count);
        foreach (var account in accounts)
        {
            if (rule.IsOfItsSerials(account.Number))
            {
                answers.Add(new AccountTakingOnAnswer.Refused(new AccountTakingOnRefusal.AccountNumberOfTheCore()));
            }
            else if (there.TryGetValue(account.Number.Value, out var before))
            {
                answers.Add(await Repeated(transaction, context, batch, account, before, cancellationToken));
            }
            else if (page.ReasonToRefuse(account) is { } reason)
            {
                answers.Add(new AccountTakingOnAnswer.Refused(reason));
            }
            else
            {
                if (await Write(transaction, context, page, account, cancellationToken) is not { } written)
                {
                    return new AccountsTakingOnOutcome.NotTakingBusiness(NotTakingBusinessReason.Due);
                }

                there.Add(written.AccountNumber, written);
                answers.Add(new AccountTakingOnAnswer.TakenOn(AccountId.Of(written.AccountId), account.Product, written.Currency));
            }
        }

        return new AccountsTakingOnOutcome.Answered(answers);
    }

    /// <summary>The customer numbers of the page that a customer has. A customer is never removed, so none is locked.</summary>
    private static async Task<HashSet<string>> CustomersOf(AccountsDbContext context, IReadOnlyList<AccountToTakeOn> accounts, CancellationToken cancellationToken)
    {
        var numbers = accounts.Select(account => account.Customer.Value).Distinct().ToList();
        return [.. await context.Customers.Where(row => numbers.Contains(row.CustomerNumber)).Select(row => row.CustomerNumber).ToListAsync(cancellationToken)];
    }

    /// <summary>The migration transit accounts that can take the other side of a balance (R7): the chart has them, in their currency, and no accounts stand under them.</summary>
    private async Task<Dictionary<Currency, GlAccountNumber>> GlAccountsOf(IReadOnlyDictionary<Currency, GlAccountNumber> named, CancellationToken cancellationToken)
    {
        var good = new Dictionary<Currency, GlAccountNumber>();
        foreach (var (currency, number) in named)
        {
            if (await chart.Read(number, cancellationToken) is { Content: { HasSubledger: false } content } && content.Currency == currency)
            {
                good.Add(currency, number);
            }
        }

        return good;
    }

    /// <summary>What a request is told whose account number an account has (R25): from that account, whatever has become of it since.</summary>
    private async Task<AccountTakingOnAnswer> Repeated(
        ModuleTransaction transaction, AccountsDbContext context, BatchNumber batch, AccountToTakeOn account, AccountRecord row, CancellationToken cancellationToken)
    {
        var id = AccountId.Of(row.AccountId);
        if (await context.AccountsTakenOn.AsNoTracking().SingleOrDefaultAsync(its => its.AccountId == row.AccountId, cancellationToken) is not { } takenOn)
        {
            return new AccountTakingOnAnswer.Refused(new AccountTakingOnRefusal.AccountNumberUsed());
        }

        var its = BatchNumber.Of(takenOn.BatchNumber);
        var opening = await postings.Read(transaction, OpeningReferences.OfAnAccount(its, id), cancellationToken);
        var before = new AccountTakenOnBefore(
            its,
            takenOn.FirstOpenedOn,
            takenOn.UnusedSince,
            CustomerNumber.Of(row.CustomerNumber),
            row.Product(),
            opening?.Lines.Single(line => line.Account == id).Amount,
            await HoldsThatWereBrought(context, id, cancellationToken),
            await FreezeThatWasBrought(context, id, cancellationToken));
        return before.IsWhatIsBrought(batch, account)
            ? new AccountTakingOnAnswer.AlreadyTakenOn(id)
            : new AccountTakingOnAnswer.Refused(new AccountTakingOnRefusal.AccountNumberUsed());
    }

    /// <summary>The holds that an account brought, in their order, whether or not they were released since.</summary>
    private static async Task<IReadOnlyList<HoldToTakeOn>> HoldsThatWereBrought(AccountsDbContext context, AccountId account, CancellationToken cancellationToken)
    {
        var prefix = TakingOnRequestIds.PrefixOfTheHoldsOf(account);
        var rows = await context.Holds.AsNoTracking()
            .Where(row => row.AccountId == account.Value && row.RequestId.StartsWith(prefix))
            .OrderBy(row => row.HoldId)
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new HoldToTakeOn(row.Amount, StatedReason.Of(row.Reason)));
    }

    /// <summary>The account freeze that an account brought, whether or not it was lifted since, or null.</summary>
    private static async Task<AccountFreezeToTakeOn?> FreezeThatWasBrought(AccountsDbContext context, AccountId account, CancellationToken cancellationToken)
    {
        var request = TakingOnRequestIds.OfAnAccountFreeze(account).Value;
        return await context.AccountFreezes.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request, cancellationToken) is { } row
            ? new AccountFreezeToTakeOn(row.Blocks, StatedReason.Of(row.Reason))
            : null;
    }

    /// <summary>
    /// Writes an account with all that it brings (R15 to R17), or gives null when the business date came to its end before its opening posting. No other transaction sees
    /// anything of it before the caller commits.
    /// </summary>
    private async Task<AccountRecord?> Write(ModuleTransaction transaction, AccountsDbContext context, Page page, AccountToTakeOn account, CancellationToken cancellationToken)
    {
        var product = page.Products[account.Product];
        var row = new AccountRecord
        {
            AccountNumber = account.Number.Value,
            CustomerNumber = account.Customer.Value,
            Currency = product.Currency,
            GlAccountNumber = product.GlAccount.Value,
            ProductCode = product.Code.Value,
            OpenedOn = page.AsAt.AddDays(1),
            OpenedBy = page.AskedBy.Name,
            OpenedAt = page.At,
            RequestId = TakingOnRequestIds.OfAnAccount(account.Number).Value,
        };
        context.Accounts.Add(row);
        await context.SaveChangesAsync(cancellationToken);

        // The database has given the account its id, by which the ledger knows it.
        var id = AccountId.Of(row.AccountId);
        if (await PostTheBalance(transaction, page, id, product, account.Balance, cancellationToken) is not { } opening)
        {
            return null;
        }

        await PlaceTheHolds(context, page, id, product.Currency, account.Holds, cancellationToken);
        var freeze = account.Freeze is { } brought ? await PlaceTheFreeze(context, page, id, brought, cancellationToken) : null;
        context.AccountBalances.Add(AccountBalanceRecord.Of(
            row, AccountBalance.OfAnAccountTakenOn(id, product.Currency, opening, account.OnHold, freeze, account.UnusedSince)));
        context.AccountsTakenOn.Add(new AccountTakenOnRecord
        {
            AccountId = row.AccountId,
            BatchNumber = page.Batch.Value,
            AsAt = page.AsAt,
            FirstOpenedOn = account.FirstOpenedOn,
            UnusedSince = account.UnusedSince,
        });
        await context.SaveChangesAsync(cancellationToken);
        return row;
    }

    /// <summary>
    /// Makes the opening posting of an account (R16), and gives its lines; or none, for an account that brings nothing. It is checked against nothing: the account
    /// is being made. It gives null when the business date came to its end by the clock since it was taken. Any other answer of the engine that is not posted is a fault,
    /// and nothing of the page stays.
    /// </summary>
    private async Task<IReadOnlyList<PostingLine>?> PostTheBalance(
        ModuleTransaction transaction, Page page, AccountId account, Product product, Money balance, CancellationToken cancellationToken)
    {
        if (balance == Money.Zero(balance.Currency))
        {
            return [];
        }

        PostingLine[] lines =
        [
            PostingLine.Of(page.MigrationTransit[product.Currency], Side.Debit, balance), PostingLine.Of(product.GlAccount, Side.Credit, balance, account, LineNumber.Of(1)),
        ];
        var asked = new PostingAsked(OpeningReferences.OfAnAccount(page.Batch, account), PostingKind.Opening, ValueDate: null, page.AskedBy, Narrative: null, lines);
        return await engine.Post(transaction, asked, cancellationToken) switch
        {
            PostingOutcome.Posted => lines,
            PostingOutcome.NotTakingBusiness => null,
            var answer => throw new InvalidOperationException($"The posting engine gave {answer} for the opening posting {asked.Reference}. Nothing of the page may stay."),
        };
    }

    /// <summary>
    /// Places the holds (R17). Neither an account freeze nor what the other holds left is looked at: all were in place at the close of the day as at, and together
    /// they fit the balance.
    /// </summary>
    private static async Task PlaceTheHolds(
        AccountsDbContext context, Page page, AccountId account, Currency currency, IReadOnlyList<HoldToTakeOn> holds, CancellationToken cancellationToken)
    {
        foreach (var (hold, at) in holds.Select((hold, at) => (hold, at)))
        {
            context.Holds.Add(new HoldRecord
            {
                AccountId = account.Value,
                Currency = currency,
                Amount = hold.Money,
                Reason = hold.Reason.Value,
                PlacedOn = page.AsAt.AddDays(1),
                PlacedBy = page.AskedBy.Name,
                PlacedAt = page.At,
                RequestId = TakingOnRequestIds.OfAHold(account, at + 1).Value,
            });

            // One by one, so that their ids are in their order.
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Places the account freeze (R17), and gives it as the balance row names it.</summary>
    private static async Task<AccountFreezeInPlace> PlaceTheFreeze(
        AccountsDbContext context, Page page, AccountId account, AccountFreezeToTakeOn freeze, CancellationToken cancellationToken)
    {
        var row = new AccountFreezeRecord
        {
            AccountId = account.Value,
            Blocks = freeze.Blocks,
            Reason = freeze.Reason.Value,
            PlacedOn = page.AsAt.AddDays(1),
            PlacedBy = page.AskedBy.Name,
            PlacedAt = page.At,
            RequestId = TakingOnRequestIds.OfAnAccountFreeze(account).Value,
        };
        context.AccountFreezes.Add(row);
        await context.SaveChangesAsync(cancellationToken);
        return new AccountFreezeInPlace(AccountFreezeId.Of(row.AccountFreezeId), freeze.Blocks);
    }

    /// <summary>What the accounts of a page are held to and written with.</summary>
    /// <param name="Batch">The batch.</param>
    /// <param name="AsAt">The day as at.</param>
    /// <param name="AskedBy">Who asks.</param>
    /// <param name="At">The system time.</param>
    /// <param name="Customers">The customer numbers of the page that a customer has.</param>
    /// <param name="Products">Every product.</param>
    /// <param name="MigrationTransit">The migration transit accounts that can take the other side of a balance.</param>
    private sealed record Page(
        BatchNumber Batch,
        BusinessDate AsAt,
        AskedBy AskedBy,
        DateTimeOffset At,
        HashSet<string> Customers,
        Dictionary<ProductCode, Product> Products,
        Dictionary<Currency, GlAccountNumber> MigrationTransit)
    {
        /// <summary>The first reason to refuse an account whose number is free, or null when there is none.</summary>
        public AccountTakingOnRefusal? ReasonToRefuse(AccountToTakeOn account)
        {
            if (!Customers.Contains(account.Customer.Value))
            {
                return new AccountTakingOnRefusal.UnknownCustomer();
            }

            if (!Products.TryGetValue(account.Product, out var product))
            {
                return new AccountTakingOnRefusal.UnknownProduct();
            }

            return account.ReasonToRefuse(product.Currency, AsAt)
                ?? (account.Balance > Money.Zero(product.Currency) && !MigrationTransit.ContainsKey(product.Currency)
                    ? new AccountTakingOnRefusal.NoMigrationTransitAccount(product.Currency)
                    : null);
        }
    }
}
