using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>What an interest payment off the cycle gave (PE2 R25).</summary>
public abstract record PayOffCycleOutcome
{
    private PayOffCycleOutcome()
    {
    }

    /// <summary>The account is paid what it had accrued up to the last close.</summary>
    public sealed record Paid(InterestPayment Payment) : PayOffCycleOutcome;

    /// <summary>The account has an interest payment that is booked on the business date, whoever asked for it. Nothing was written.</summary>
    public sealed record AlreadyPaid(InterestPayment Payment) : PayOffCycleOutcome;

    /// <summary>The account has accrued nothing, or what does not round to an amount above zero. Nothing was written.</summary>
    public sealed record NothingToPay : PayOffCycleOutcome;

    /// <summary>No account has the number.</summary>
    public sealed record UnknownAccount : PayOffCycleOutcome;

    /// <summary>The account is closed. What is left of its accrued interest is never paid.</summary>
    public sealed record AccountClosed : PayOffCycleOutcome;

    /// <summary>
    /// A posting with an earlier value date was booked to the account on the business date. What it changes of the interest is worked out when the date closes, and the
    /// account can be paid on the next one.
    /// </summary>
    public sealed record BackDatedToday(BusinessDate BusinessDate) : PayOffCycleOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PayOffCycleOutcome;
}

/// <summary>
/// The use case of an interest payment off the cycle (PE2 R25, ADR 0009 point 24): an operator has an account paid what it has accrued, on a day that is
/// not the first of a month, before the account is closed. It is given no amount and no date, and has no request id: it names a state, "what this account has
/// accrued is paid", so it is harmless to repeat. The tax of it is withheld by what the customer has given the bank at that moment (PE4 R17).
/// </summary>
public sealed class PayingOffCycle
{
    private readonly ModuleTransactions _transactions;
    private readonly BusinessDateTaking _taking;
    private readonly AccountReading _accounts;
    private readonly ProductReading _products;
    private readonly AccountsWithProductsReading _withCustomers;
    private readonly TaxAssessing _tax;
    private readonly BankPostings _postings;
    private readonly BackDatedLinesReading _backDated;
    private readonly TimeProvider _time;
    private readonly Counter<long> _payments;
    private readonly Counter<long> _withholdings;
    private readonly ILogger<PayingOffCycle> _logger;

    public PayingOffCycle(
        ModuleTransactions transactions,
        BusinessDateTaking taking,
        AccountReading accounts,
        ProductReading products,
        AccountsWithProductsReading withCustomers,
        TaxAssessing tax,
        BankPostings postings,
        BackDatedLinesReading backDated,
        TimeProvider time,
        IMeterFactory meters,
        ILogger<PayingOffCycle> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_transactions, _taking, _accounts, _products, _postings, _time, _logger) = (transactions, taking, accounts, products, postings, time, logger);
        (_withCustomers, _tax, _backDated) = (withCustomers, tax, backDated);
        var meter = meters.Create(LedgerMeter.Name);
        _payments = meter.CreateCounter<long>(InterestMeter.Payments, description: "Interest payments that were made.");
        _withholdings = meter.CreateWithholdings();
    }

    /// <summary>Pays an account what it has accrued.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public async Task<PayOffCycleOutcome> Pay(AccountNumber account, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(askedBy);

        // Another request that paid at the same moment has committed: run once more, the use case finds its interest payment.
        var outcome = await RunOnce(account, askedBy, cancellationToken)
            ?? await RunOnce(account, askedBy, cancellationToken)
            ?? throw new InvalidOperationException($"The interest of the account {account} is posted on the business date, and no interest payment of it is there.");
        if (outcome is PayOffCycleOutcome.Paid { Payment: var payment })
        {
            _payments.Add(1, new KeyValuePair<string, object?>(InterestMeter.Occasion, InterestMeter.OffCycle));
            if (payment.Withholding is { } withholding)
            {
                _withholdings.Count([withholding.Treatment]);
            }

            _logger.LogInformation(
                "Paid the interest of the account {AccountNumber}, off the cycle, by the interest payment {InterestPaymentId}, which {AskedBy} asked for.",
                account.Value, payment.Id, askedBy.Name);
        }

        return outcome;
    }

    /// <summary>One run of the use case. It gives null when the posting of the interest payment is there, and the interest payment was not.</summary>
    private async Task<PayOffCycleOutcome?> RunOnce(AccountNumber account, AskedBy askedBy, CancellationToken cancellationToken)
    {
        try
        {
            return await _transactions.RecordOnce((transaction, token) => Record(transaction, account, askedBy, token), cancellationToken) is UseCaseOutcome<PayOffCycleOutcome?>.Done { Value: var outcome }
                ? outcome
                : new PayOffCycleOutcome.TryAgainLater();
        }
        catch (PaidWithAnotherTaxException)
        {
            return null;
        }
    }

    private async Task<PayOffCycleOutcome?> Record(ModuleTransaction transaction, AccountNumber number, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await _taking.Take(transaction, cancellationToken);
        if (await _accounts.Read(transaction, number, cancellationToken) is not { } account)
        {
            return new PayOffCycleOutcome.UnknownAccount();
        }

        await using var context = transaction.InterestContext();
        if (await PaidOn(context, account.Id, took, cancellationToken) is { } paid)
        {
            return new PayOffCycleOutcome.AlreadyPaid(await WithItsWithholding(context, paid, cancellationToken));
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new PayOffCycleOutcome.TryAgainLater();
        }

        if (account.Balance.State == AccountState.Closed)
        {
            return new PayOffCycleOutcome.AccountClosed();
        }

        var row = await context.AccruedInterest.SingleOrDefaultAsync(its => its.AccountId == account.Id.Value, cancellationToken);
        if (row is null || AccruedMoney.ToPay(row.Amount) is not { } money)
        {
            return new PayOffCycleOutcome.NothingToPay();
        }

        // Read with no lock on the account: a back-dated posting that comes right after it is like one that comes after the interest payment.
        if (await _backDated.Any(transaction, businessDate, account.Id, cancellationToken))
        {
            return new PayOffCycleOutcome.BackDatedToday(businessDate);
        }

        var toMake = await WithItsTax(transaction, businessDate, account, row, money, cancellationToken);
        switch (await _postings.Post(transaction, [.. toMake.PostingsOn(businessDate)], closing: null, askedBy, cancellationToken))
        {
            case BankPostingsOutcome.Answered { Answers: [BankPostingAnswer.AlreadyPosted, not BankPostingAnswer.AlreadyPosted] }:
                // The tax of this run may be posted, and no withholding names it: it has to go with the transaction.
                throw new PaidWithAnotherTaxException();
            case BankPostingsOutcome.Answered { Answers: [not BankPostingAnswer.Refused, ..] and var answers }:
                if (PaymentWriting.Booked([toMake], answers) is not [var booked])
                {
                    return null;
                }

                var payments = await context.Write([booked], offCycle: true, askedBy, _time.GetUtcNow(), cancellationToken);
                return new PayOffCycleOutcome.Paid(await WithItsWithholding(context, payments.Single(), cancellationToken));
            case BankPostingsOutcome.Answered { Answers: [BankPostingAnswer.Refused { Reason: BankPostingRefusal.AccountClosed }, ..] }:
                return new PayOffCycleOutcome.AccountClosed();
            case BankPostingsOutcome.NotTakingBusiness:
                // The business date came to its end by the clock since it was taken.
                return new PayOffCycleOutcome.TryAgainLater();
            case var other:
                throw new InvalidOperationException($"The interest of the account {number} could not be booked: {other}.");
        }
    }

    /// <summary>The interest payment that is to be made, with its tax when the product of the account names a tax payable.</summary>
    private async Task<PaymentToMake> WithItsTax(
        ModuleTransaction transaction, BusinessDate date, Account account, AccruedInterestRecord row, Money money, CancellationToken cancellationToken)
    {
        var product = await _products.ProductThatPays(account, cancellationToken);
        TaxToWithhold? tax = null;
        if (product.TaxPayable is { } taxPayable)
        {
            var customer = (await _withCustomers.Read(transaction, [account.Id], cancellationToken)).Single();
            tax = (await _tax.Assess(transaction, date, [new InterestToTax(customer.Customer, customer.CustomerKind, taxPayable, money)], cancellationToken)).Single();
        }

        return new PaymentToMake(row, money, product.InterestGlAccounts!.Payable, tax);
    }

    private static async Task<InterestPayment> WithItsWithholding(InterestDbContext context, InterestPaymentRecord payment, CancellationToken cancellationToken) =>
        InterestPayment.Of(payment, await context.Withholdings.AsNoTracking().SingleOrDefaultAsync(row => row.InterestPaymentId == payment.InterestPaymentId, cancellationToken));

    /// <summary>The interest payment of the account that is booked on the business date, whatever the state of that date, or null.</summary>
    private static async Task<InterestPaymentRecord?> PaidOn(InterestDbContext context, AccountId account, TakeBusinessDateOutcome took, CancellationToken cancellationToken)
    {
        return OperatorReading.DateOf(took) is { } its
            ? await context.InterestPayments.AsNoTracking().SingleOrDefaultAsync(row => row.AccountId == account.Value && row.BusinessDate == its, cancellationToken)
            : null;
    }

    /// <summary>
    /// Another request has paid the account since this run looked, by other tax data than this run has read (PE4 R17). It leaves the transaction as an exception, so that
    /// nothing of the run is committed, and reaches nobody but the use case.
    /// </summary>
    private sealed class PaidWithAnotherTaxException : Exception;
}
