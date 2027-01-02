using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.TakingOn;

/// <summary>What the taking on of one account gave (MG3 R24).</summary>
public abstract record TakeAccountOnAnswer
{
    private TakeAccountOnAnswer()
    {
    }

    /// <summary>The core has the account from now on, with all that it brought.</summary>
    public sealed record TakenOn(AccountNumber Number) : TakeAccountOnAnswer;

    /// <summary>The account was taken on with the same before, whatever has become of it since. Nothing changed.</summary>
    public sealed record AlreadyTakenOn : TakeAccountOnAnswer;

    /// <summary>It is refused. Nothing of it was written.</summary>
    public sealed record Refused(TakeAccountOnRefusal Reason) : TakeAccountOnAnswer;
}

/// <summary>What a taking on of accounts gave (MG3 R24).</summary>
public abstract record TakeAccountsOnOutcome
{
    private TakeAccountsOnOutcome()
    {
    }

    /// <summary>Each account has its answer, in the order in which they were given.</summary>
    public sealed record Answered(IReadOnlyList<TakeAccountOnAnswer> Answers) : TakeAccountsOnOutcome;

    /// <summary>The day as at is not the day before the business date, which is given (R6). Nothing was written.</summary>
    public sealed record NotTheDayBefore(BusinessDate BusinessDate) : TakeAccountsOnOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. Nothing was written, and the same may be asked again.</summary>
    public sealed record TryAgainLater : TakeAccountsOnOutcome;
}

/// <summary>
/// The use case that takes accounts on (MG3 R24): a page of accounts that were kept elsewhere before, each with its number, its balance, its holds, its account
/// freeze and what it had earned. It is the one that a load calls, and one module transaction. It is harmless to repeat by the account number. An account that is
/// refused does not stop the next.
/// </summary>
public sealed class TakingOnAccounts(
    ModuleTransactions transactions, BusinessDateTaking taking, ProductReading products, AccountsTakingOn accounts, PostingEngine engine, ILogger<TakingOnAccounts> logger)
{
    /// <summary>The most accounts of one page.</summary>
    public const int LongestPage = 500;

    /// <summary>The most holds that the accounts of one page bring.</summary>
    public const int MostHolds = 5_000;

    /// <summary>
    /// Takes the accounts on. Throws for a list of none, for one that is longer than a page or brings more holds than one, and for a currency with two migration
    /// transit accounts.
    /// </summary>
    /// <param name="batch">The batch that brings them.</param>
    /// <param name="asAt">The day at whose close they were as they are brought.</param>
    /// <param name="migrationTransit">The migration transit account of each currency that the page needs one for.</param>
    /// <param name="page">The accounts.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<TakeAccountsOnOutcome> TakeOn(
        BatchNumber batch,
        BusinessDate asAt,
        IReadOnlyList<MigrationTransitAccount> migrationTransit,
        IReadOnlyList<AccountWithInterest> page,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(askedBy);
        HoldToAPage(page);
        var transit = ByCurrency(migrationTransit);
        var outcome = await Run((transaction, token) => Record(transaction, batch, asAt, transit, page, askedBy, token), cancellationToken);
        switch (outcome)
        {
            case TakeAccountsOnOutcome.Answered { Answers: var answers }:
                Log(batch, asAt, page, answers, askedBy);
                break;
            case TakeAccountsOnOutcome.NotTheDayBefore:
                logger.LogInformation(
                    "Refused to take accounts on for the batch {BatchNumber}, as at {AsAt}, which {AskedBy} asked for: {Reason}.", batch.Value, asAt, askedBy.Name, "notTheDayBefore");
                break;
        }

        return outcome;
    }

    private async Task<TakeAccountsOnOutcome> Run(Func<ModuleTransaction, CancellationToken, Task<TakeAccountsOnOutcome>> useCase, CancellationToken cancellationToken)
    {
        try
        {
            return await transactions.RecordOnce(useCase, cancellationToken) is UseCaseOutcome<TakeAccountsOnOutcome>.Done { Value: var answer } ? answer : new TakeAccountsOnOutcome.TryAgainLater();
        }
        catch (DateEndedException)
        {
            return new TakeAccountsOnOutcome.TryAgainLater();
        }
    }

    private static void HoldToAPage(IReadOnlyList<AccountWithInterest> page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Count is < 1 or > LongestPage)
        {
            throw new ArgumentException($"A page has 1 to {LongestPage} accounts, and this one has {page.Count}.", nameof(page));
        }

        if (page.Sum(its => its.Account.Holds.Count) is > MostHolds and var holds)
        {
            throw new ArgumentException($"The accounts of a page bring {MostHolds} holds at most, and those of this one bring {holds}.", nameof(page));
        }
    }

    private static Dictionary<Currency, GlAccountNumber> ByCurrency(IReadOnlyList<MigrationTransitAccount> migrationTransit)
    {
        ArgumentNullException.ThrowIfNull(migrationTransit);
        return migrationTransit.GroupBy(its => its.Currency).FirstOrDefault(its => its.Count() > 1) is { } twice
            ? throw new ArgumentException($"A currency has one migration transit account, and {twice.Key.Code} was given {twice.Count()}.", nameof(migrationTransit))
            : migrationTransit.ToDictionary(its => its.Currency, its => its.GlAccount);
    }

    private async Task<TakeAccountsOnOutcome> Record(
        ModuleTransaction transaction,
        BatchNumber batch,
        BusinessDate asAt,
        Dictionary<Currency, GlAccountNumber> transit,
        IReadOnlyList<AccountWithInterest> page,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        if (await taking.Take(transaction, cancellationToken) is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new TakeAccountsOnOutcome.TryAgainLater();
        }

        if (!DayAsAt.IsTheDayBefore(asAt, businessDate))
        {
            return new TakeAccountsOnOutcome.NotTheDayBefore(businessDate);
        }

        // An account whose product is not there goes on: it is for Core.Accounts to say so, after what it looks for first.
        var glAccounts = (await products.Read(transaction, cancellationToken)).ToDictionary(product => product.Code, product => (product.Currency, product.InterestGlAccounts));
        var refused = page.Select(its => glAccounts.TryGetValue(its.Account.Product, out var product)
            ? OpeningInterest.ReasonToRefuse(product.Currency, product.InterestGlAccounts, its.OpeningAccruedInterest)
            : null).ToList();
        var asked = page.Where((_, at) => refused[at] is null).ToList();
        if (await accounts.TakeOn(transaction, batch, asAt, transit, asked.ConvertAll(its => its.Account), askedBy, cancellationToken) is not AccountsTakingOnOutcome.Answered answered)
        {
            throw new DateEndedException();
        }

        await using var context = transaction.InterestContext();
        var takenOn = asked.Zip(answered.Answers)
            .Where(its => its.Second is AccountTakingOnAnswer.TakenOn)
            .Select(its => (its.First.OpeningAccruedInterest, ((AccountTakingOnAnswer.TakenOn)its.Second).Id, glAccounts[its.First.Account.Product].InterestGlAccounts))
            .Where(its => its.InterestGlAccounts is not null)
            .Select(its => new Brought(its.Id, its.InterestGlAccounts!, its.OpeningAccruedInterest))
            .ToList();
        await Write(transaction, context, batch, asAt, takenOn, askedBy, cancellationToken);

        // Read after the page is written: an account that the page names twice is answered from the first.
        var before = answered.Answers.OfType<AccountTakingOnAnswer.AlreadyTakenOn>().Select(its => its.Id.Value).ToList();
        var records = await context.OpeningAccruedInterest.AsNoTracking()
            .Where(row => before.Contains(row.AccountId))
            .ToDictionaryAsync(row => row.AccountId, row => row.Amount, cancellationToken);
        var ofTheAsked = new Queue<TakeAccountOnAnswer>(asked.Zip(answered.Answers, (its, answer) => Answer(its, answer, records)));
        return new TakeAccountsOnOutcome.Answered(refused.ConvertAll(reason => reason is null ? ofTheAsked.Dequeue() : new TakeAccountOnAnswer.Refused(reason)));
    }

    /// <summary>What an account is told that Core.Accounts was asked to take on.</summary>
    /// <param name="its">The account.</param>
    /// <param name="answer">What Core.Accounts answered.</param>
    /// <param name="records">The opening accrued interest of each account that was taken on already, by its account id.</param>
    private static TakeAccountOnAnswer Answer(AccountWithInterest its, AccountTakingOnAnswer answer, Dictionary<long, UnroundedAmount> records) => answer switch
    {
        AccountTakingOnAnswer.TakenOn => new TakeAccountOnAnswer.TakenOn(its.Account.Number),
        AccountTakingOnAnswer.Refused refused => new TakeAccountOnAnswer.Refused(new TakeAccountOnRefusal.OfTheAccount(refused.Reason)),

        // An account under a product that pays no interest has no record, which is what an amount of zero is.
        AccountTakingOnAnswer.AlreadyTakenOn { Id: var id } =>
            (records.GetValueOrDefault(id.Value) ?? UnroundedAmount.Zero(its.OpeningAccruedInterest.Currency)) == its.OpeningAccruedInterest
                ? new TakeAccountOnAnswer.AlreadyTakenOn()
                : new TakeAccountOnAnswer.Refused(new TakeAccountOnRefusal.OfTheAccount(new AccountTakingOnRefusal.AccountNumberUsed())),
        _ => throw new InvalidOperationException($"Core.Accounts gave {answer}."),
    };

    /// <summary>
    /// Writes the record and the interest row of each account (R21 and R22), and books what they round to by one posting (R23). It is not booked for a close: no date
    /// is closing.
    /// </summary>
    private async Task Write(
        ModuleTransaction transaction,
        InterestDbContext context,
        BatchNumber batch,
        BusinessDate asAt,
        IReadOnlyList<Brought> brought,
        AskedBy askedBy,
        CancellationToken cancellationToken)
    {
        if (brought.Count == 0)
        {
            return;
        }

        foreach (var its in brought)
        {
            var (account, currency) = (its.Account.Value, its.Amount.Currency);
            context.OpeningAccruedInterest.Add(new OpeningAccruedInterestRecord { AccountId = account, Currency = currency, Amount = its.Amount, AsAt = asAt });
            context.AccruedInterest.Add(new AccruedInterestRecord { AccountId = account, Currency = currency, Amount = its.Amount, AccruedThrough = asAt });
        }

        await context.SaveChangesAsync(cancellationToken);
        var lines = PageLines.Of(brought.Select(its => new AccrualToBook(its.GlAccounts, AccruedMoney.Rounded(its.Amount))));
        if (lines.Count == 0)
        {
            return;
        }

        var reference = OpeningReferences.OfAPageOfInterest(batch, brought.MinBy(its => its.Account.Value)!.Account);
        var asked = new PostingAsked(reference, PostingKind.Accrual, ValueDate: null, askedBy, Narrative: null, lines);
        switch (await engine.Post(transaction, asked, cancellationToken))
        {
            case PostingOutcome.Posted:
                break;
            case PostingOutcome.NotTakingBusiness:
                throw new DateEndedException();
            case var answer:
                throw new InvalidOperationException($"The posting engine gave {answer} for the opening accrued interest {reference}. Nothing of the page may stay.");
        }
    }

    private void Log(BatchNumber batch, BusinessDate asAt, IReadOnlyList<AccountWithInterest> page, IReadOnlyList<TakeAccountOnAnswer> answers, AskedBy askedBy)
    {
        logger.LogInformation(
            "Took accounts on for the batch {BatchNumber}, as at {AsAt}, which {AskedBy} asked for: {TakenOn} taken on, {AlreadyTakenOn} taken on already, {Refused} refused.",
            batch.Value,
            asAt,
            askedBy.Name,
            answers.Count(answer => answer is TakeAccountOnAnswer.TakenOn),
            answers.Count(answer => answer is TakeAccountOnAnswer.AlreadyTakenOn),
            answers.Count(answer => answer is TakeAccountOnAnswer.Refused));
        foreach (var (its, answer) in page.Zip(answers))
        {
            if (answer is TakeAccountOnAnswer.Refused { Reason: var reason })
            {
                // Two accounts under one number is a fault of the batch or of the core, and not of the bank's business, so it is a warning.
                logger.Log(
                    reason is TakeAccountOnRefusal.OfTheAccount { Reason: AccountTakingOnRefusal.AccountNumberUsed } ? LogLevel.Warning : LogLevel.Information,
                    "Refused to take on the account {AccountNumber}: {Reason}.",
                    its.Account.Number.Value,
                    reason.Word);
            }
        }
    }

    /// <summary>The business date came to its end by the clock while the page was written. It ends the transaction, so that nothing of the page stays.</summary>
    private sealed class DateEndedException : Exception;

    /// <summary>What an account that was taken on had earned, under a product that names its GL accounts of interest.</summary>
    private sealed record Brought(AccountId Account, InterestGlAccounts GlAccounts, UnroundedAmount Amount);
}
