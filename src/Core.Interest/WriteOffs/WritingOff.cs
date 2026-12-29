using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.WriteOffs;

/// <summary>What writing off the accrued interest of an account gave (PE6 R20).</summary>
public abstract record WriteOffOutcome
{
    private WriteOffOutcome()
    {
    }

    /// <summary>What the account had accrued below zero is given up.</summary>
    public sealed record WrittenOff(InterestWriteOff WriteOff) : WriteOffOutcome;

    /// <summary>The account has a write-off that is booked on the business date, whoever asked for it. Nothing was written.</summary>
    public sealed record AlreadyWrittenOff(InterestWriteOff WriteOff) : WriteOffOutcome;

    /// <summary>The account has accrued nothing, or what does not round to an amount below zero. Nothing was written.</summary>
    public sealed record NothingToWriteOff : WriteOffOutcome;

    /// <summary>No account has the number.</summary>
    public sealed record UnknownAccount : WriteOffOutcome;

    /// <summary>The account is closed.</summary>
    public sealed record AccountClosed : WriteOffOutcome;

    /// <summary>What would be written off is not what the operator expects. Nothing was written.</summary>
    /// <param name="AccruedInterest">What the account has accrued, below zero.</param>
    /// <param name="Amount">What that rounds to, without its sign.</param>
    public sealed record NotTheExpectedAmount(UnroundedAmount AccruedInterest, Money Amount) : WriteOffOutcome;

    /// <summary>
    /// A posting with an earlier value date was booked to the account on the business date. When the date closes it may give back a part of what would be written off,
    /// or take more. Nothing was written, and it can be asked again on the next business date.
    /// </summary>
    public sealed record BackDatedToday(BusinessDate BusinessDate) : WriteOffOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : WriteOffOutcome;
}

/// <summary>
/// The use case that writes accrued interest off (PE6 R20, ADR 0009 point 33): an operator has the bank give up what an account has accrued below zero, before the
/// account is closed, or because it earns too little to earn that back. It is given no date, and has no request id: it names a state, "what this account has accrued
/// below zero is given up", and the amount that the operator expects that to be, so it is harmless to repeat on any date. No money of the customer moves, and it
/// takes no lock on the account.
/// </summary>
public sealed class WritingOff(
    ModuleTransactions transactions,
    BusinessDateTaking taking,
    AccountReading accounts,
    ProductReading products,
    PostingEngine engine,
    BackDatedLinesReading backDated,
    TimeProvider time,
    ILogger<WritingOff> logger)
{
    /// <summary>Writes off what an account has accrued below zero, the whole of it.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="expected">What the operator means to give up. It is compared with what there is to write off, and decides nothing of it.</param>
    /// <param name="reason">Why.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<WriteOffOutcome> WriteOff(AccountNumber account, Money expected, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(askedBy);

        // Another request that wrote off at the same moment has committed: run once more, the use case finds its write-off.
        var outcome = await RunOnce(account, expected, reason, askedBy, cancellationToken)
            ?? await RunOnce(account, expected, reason, askedBy, cancellationToken)
            ?? throw new InvalidOperationException($"A write-off of the account {account} is posted on the business date, and no write-off of it is there.");
        if (outcome is WriteOffOutcome.WrittenOff { WriteOff: var writeOff })
        {
            logger.LogInformation(
                "Wrote off the accrued interest of the account {AccountNumber}, by the interest write-off {InterestWriteOffId}, which {AskedBy} asked for.",
                account.Value, writeOff.Id, askedBy.Name);
        }

        return outcome;
    }

    /// <summary>One run of the use case. It gives null when the posting of the write-off is there, and the write-off was not.</summary>
    private async Task<WriteOffOutcome?> RunOnce(AccountNumber account, Money expected, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken) =>
        await transactions.RecordOnce((transaction, token) => Record(transaction, account, expected, reason, askedBy, token), cancellationToken) is UseCaseOutcome<WriteOffOutcome?>.Done { Value: var outcome }
            ? outcome
            : new WriteOffOutcome.TryAgainLater();

    private async Task<WriteOffOutcome?> Record(
        ModuleTransaction transaction, AccountNumber number, Money expected, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        if (await accounts.Read(transaction, number, cancellationToken) is not { } account)
        {
            return new WriteOffOutcome.UnknownAccount();
        }

        await using var context = transaction.InterestContext();
        if (OperatorReading.DateOf(took) is { } date
            && await context.InterestWriteOffs.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == account.Id.Value && row.BusinessDate == date, cancellationToken) is { } before)
        {
            return new WriteOffOutcome.AlreadyWrittenOff(InterestWriteOff.Of(before));
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new WriteOffOutcome.TryAgainLater();
        }

        if (account.Balance.State == AccountState.Closed)
        {
            return new WriteOffOutcome.AccountClosed();
        }

        var row = await context.AccruedInterest.SingleOrDefaultAsync(its => its.AccountId == account.Id.Value, cancellationToken);
        if (row is null || AccruedMoney.ToWriteOff(row.Amount) is not { } money)
        {
            return new WriteOffOutcome.NothingToWriteOff();
        }

        if (money != expected)
        {
            return new WriteOffOutcome.NotTheExpectedAmount(row.Amount, money);
        }

        // Read with no lock on the account: a back-dated posting that comes right after it is like one that comes after the write-off.
        if (await backDated.Any(transaction, businessDate, account.Id, cancellationToken))
        {
            return new WriteOffOutcome.BackDatedToday(businessDate);
        }

        var ofItsProduct = await products.InterestGlAccountsOf(account, cancellationToken);
        PostingLine[] lines = [PostingLine.Of(ofItsProduct.Expense, Side.Debit, money), PostingLine.Of(ofItsProduct.Payable, Side.Credit, money)];
        var asked = new PostingAsked(InterestReferences.OfAWriteOff(businessDate, account.Id), PostingKind.Accrual, ValueDate: null, askedBy, Narrative: null, lines);
        switch (await engine.Post(transaction, asked, cancellationToken))
        {
            case PostingOutcome.Posted posted:
                var writeOff = new InterestWriteOffRecord
                {
                    AccountId = row.AccountId,
                    BusinessDate = posted.BookingDate,
                    Currency = row.Currency,
                    AccruedInterest = row.Amount,
                    Amount = money,
                    PostingId = posted.PostingId.Value,
                    Reason = reason.Value,
                    WrittenOffBy = askedBy.Name,
                    WrittenOffAt = time.GetUtcNow(),
                };
                context.InterestWriteOffs.Add(writeOff);
                row.Amount = UnroundedAmount.Zero(row.Currency);
                await context.SaveChangesAsync(cancellationToken);
                return new WriteOffOutcome.WrittenOff(InterestWriteOff.Of(writeOff));
            case PostingOutcome.AlreadyPosted:
                return null;
            case PostingOutcome.NotTakingBusiness:
                // The business date came to its end by the clock since it was taken.
                return new WriteOffOutcome.TryAgainLater();
            case var other:
                throw new InvalidOperationException($"The accrued interest of the account {number} could not be written off: {other}.");
        }
    }
}
