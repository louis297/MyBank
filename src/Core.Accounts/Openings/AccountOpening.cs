using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Openings;

/// <summary>What opening an account gave (CL2 R12).</summary>
public abstract record OpenAccountOutcome
{
    private OpenAccountOutcome()
    {
    }

    /// <summary>The customer has the account from now on, under this number.</summary>
    public sealed record Opened(AccountNumber Number) : OpenAccountOutcome;

    /// <summary>The request id opened this account, with the same content. Nothing changed.</summary>
    public sealed record AlreadyOpened(AccountNumber Number) : OpenAccountOutcome;

    /// <summary>The request id opened an account with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : OpenAccountOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(OpeningRefusal Reason) : OpenAccountOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : OpenAccountOutcome;
}

/// <summary>
/// The use case that opens an account for a customer, under a product (CL2 R12, PE1 R17). It is harmless to repeat by its request id, on any
/// later day and whatever the state of the business date. The product gives the account its currency and the GL account that it stands under,
/// and the account number is what the core's rule gives. Nothing is posted: the account has a balance row from its opening on, with no money
/// and no line (CL7 R8).
/// </summary>
public sealed class AccountOpening(
    ModuleTransactions transactions, BusinessDateTaking taking, ProductReading products, IAccountNumberRule rule, TimeProvider time, ILogger<AccountOpening> logger)
{
    public async Task<OpenAccountOutcome> Open(RequestId request, AccountContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(askedBy);
        var run = await transactions.RecordOnce((transaction, token) => Record(transaction, request, content, askedBy, token), cancellationToken);
        if (run is not UseCaseOutcome<Answer>.Done { Value: var answer })
        {
            return new OpenAccountOutcome.TryAgainLater();
        }

        switch (answer.Outcome)
        {
            case OpenAccountOutcome.Opened opened:
                logger.LogInformation(
                    "Opened the account {AccountNumber} of the customer {CustomerNumber}, in {Currency}, under the product {ProductCode}, for the request {RequestId}, which {AskedBy} sent.",
                    opened.Number.Value, content.Customer.Value, answer.Currency?.Code, content.Product.Value, request.Value, askedBy.Name);
                break;
            case OpenAccountOutcome.Refused refused:
                logger.LogInformation("Refused to open an account for the request {RequestId}: {Reason}.", request.Value, refused.Reason.Word);
                break;
            case OpenAccountOutcome.RequestIdReused:
                logger.LogWarning("{AskedBy} sent the request id {RequestId} again, to open an account. It opened one with other content.", askedBy.Name, request.Value);
                break;
        }

        return answer.Outcome;
    }

    private async Task<Answer> Record(ModuleTransaction transaction, RequestId request, AccountContent content, AskedBy askedBy, CancellationToken cancellationToken)
    {
        var took = await taking.Take(transaction, cancellationToken);
        await using var context = transaction.AccountsContext();

        // What the request opened is told whatever the state of the business date.
        if (await context.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == request.Value, cancellationToken) is { } before)
        {
            return new(before.Content() == content ? new OpenAccountOutcome.AlreadyOpened(AccountNumber.Of(before.AccountNumber)) : new OpenAccountOutcome.RequestIdReused());
        }

        if (took is not TakeBusinessDateOutcome.Taken { Date: var businessDate })
        {
            return new(new OpenAccountOutcome.TryAgainLater());
        }

        // A customer and a product never change and are never removed, so neither is locked, and the product is read outside the transaction.
        if (!await context.Customers.AnyAsync(row => row.CustomerNumber == content.Customer.Value, cancellationToken))
        {
            return Refused(new OpeningRefusal.UnknownCustomer());
        }

        if (await products.Read(content.Product, cancellationToken) is not { Product: var product })
        {
            return Refused(new OpeningRefusal.UnknownProduct());
        }

        var series = await context.Lock(NumberSeries.Account, cancellationToken);
        if (NextAccountNumber.From(rule, series.Taken) is not { } next)
        {
            return Refused(new OpeningRefusal.NoAccountNumberLeft());
        }

        series.Taken = next.Taken;
        var account = new AccountRecord
        {
            AccountNumber = next.Number.Value,
            CustomerNumber = content.Customer.Value,
            Currency = product.Currency,
            GlAccountNumber = product.GlAccount.Value,
            ProductCode = product.Code.Value,
            OpenedOn = businessDate,
            OpenedBy = askedBy.Name,
            OpenedAt = time.GetUtcNow(),
            RequestId = request.Value,
        };
        context.Accounts.Add(account);
        await context.SaveChangesAsync(cancellationToken);

        // The database has given the account its id.
        context.AccountBalances.Add(AccountBalanceRecord.Of(account, AccountBalance.OfANewAccount(account.Currency, businessDate)));
        await context.SaveChangesAsync(cancellationToken);
        return new(new OpenAccountOutcome.Opened(next.Number), product.Currency);
    }

    private static Answer Refused(OpeningRefusal reason) => new(new OpenAccountOutcome.Refused(reason));

    /// <summary>What a run gave.</summary>
    /// <param name="Outcome">What the caller is told.</param>
    /// <param name="Currency">The currency of the account that was opened, which its product gave it. It is for the log.</param>
    private sealed record Answer(OpenAccountOutcome Outcome, Currency? Currency = null);
}
