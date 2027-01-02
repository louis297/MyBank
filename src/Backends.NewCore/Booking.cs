using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.Domain;
using AccountNumber = MyBank.Core.Accounts.Domain.AccountNumber;
using LedgerRefusal = MyBank.Core.Ledger.Domain.RefusalReason;
using RefusalReason = MyBank.Backends.Port.Domain.RefusalReason;

namespace MyBank.Backends.NewCore;

/// <summary>
/// Makes a booking of the port as one account posting of the core, against the settlement account of its currency, and gives the core's answer as the port's
/// (MG1 R22 to R26). It never answers a refusal that it guessed.
/// </summary>
internal sealed class Booking(AccountPostings postings, AccountReading accounts, IAccountNumberRule rule, NewCoreSettings settings, Action<string> error)
{
    /// <summary>Who asks for the posting (R22).</summary>
    private static readonly AskedBy BackendPort = AskedBy.Of("backend-port");

    public async Task<BookingAnswer> Make(BookingRequest booking, CancellationToken cancellationToken)
    {
        if (rule.Read(booking.Account.Text) is not { } account)
        {
            return new BookingAnswer.Refused(RefusalReason.UnknownAccount);
        }

        if (settings.SettlementAccountOf(booking.Amount.Currency) is not { } settlementAccount)
        {
            return await WithNoSettlementAccount(booking, account, cancellationToken);
        }

        var reference = PostingReference.Of(booking.Reference.Text);
        var outcome = booking.Direction == Direction.Credit
            ? await postings.Credit(reference, account, booking.Amount, settlementAccount, null, null, BackendPort, cancellationToken)
            : await postings.Debit(reference, account, booking.Amount, settlementAccount, null, null, BackendPort, cancellationToken);
        return outcome switch
        {
            AccountPostingOutcome.Posted or AccountPostingOutcome.AlreadyPosted => new BookingAnswer.Booked(),
            AccountPostingOutcome.Refused { Reason: var reason } => Refused(booking, reason),
            AccountPostingOutcome.RefusedByTheLedger { Reason: var reason } => RefusedByTheLedger(booking, settlementAccount, reason),
            AccountPostingOutcome.TryAgainLater => new BookingAnswer.TryAgainLater("The new core is not taking business now, or did not grant a lock in time"),
            _ => throw new InvalidOperationException($"The new core gave {outcome.GetType().Name}."),
        };
    }

    /// <summary>A reason of the bank's business, with its word of the port. A reason that has none cannot arise for a booking (R23), so the tests ask for it here.</summary>
    internal BookingAnswer Refused(BookingRequest booking, AccountPostingRefusal reason) => reason switch
    {
        AccountPostingRefusal.UnknownAccount => new BookingAnswer.Refused(RefusalReason.UnknownAccount),
        AccountPostingRefusal.WrongCurrency => new BookingAnswer.Refused(RefusalReason.CurrencyDiffers),
        AccountPostingRefusal.AccountClosed => new BookingAnswer.Refused(RefusalReason.AccountClosed),
        AccountPostingRefusal.AccountFrozen or AccountPostingRefusal.AccountDormant => new BookingAnswer.Refused(RefusalReason.AccountBlocked),
        AccountPostingRefusal.InsufficientFunds => new BookingAnswer.Refused(RefusalReason.InsufficientFunds),
        _ => ForAPerson($"The new core refused the booking: {reason.Word}", booking),
    };

    /// <summary>A reason of bookkeeping (R24): the reference holds another booking, or a setting names no GL account that a booking can go against.</summary>
    private BookingAnswer.TryAgainLater RefusedByTheLedger(BookingRequest booking, GlAccountNumber settlementAccount, LedgerRefusal reason) => reason is LedgerRefusal.ReferenceUsed
        ? ForAPerson($"The new core holds another booking for the booking reference: {reason.Word}", booking)
        : ForAPerson($"The new core refused the settlement account {settlementAccount} for {booking.Amount.Currency}: {reason.Word}", booking);

    /// <summary>The posting cannot be asked for, so the account says what the answer is (R24).</summary>
    private async Task<BookingAnswer> WithNoSettlementAccount(BookingRequest booking, AccountNumber number, CancellationToken cancellationToken) =>
        await accounts.Read(number, cancellationToken) is not { } account ? new BookingAnswer.Refused(RefusalReason.UnknownAccount)
        : account.Currency != booking.Amount.Currency ? new BookingAnswer.Refused(RefusalReason.CurrencyDiffers)
        : ForAPerson($"No settlement account is named for {booking.Amount.Currency}", booking);

    /// <summary>Try again later, with a line for the log (R26). The line names the booking and its account, which the answer does not (R25), and neither holds an amount.</summary>
    private BookingAnswer.TryAgainLater ForAPerson(string reason, BookingRequest booking)
    {
        error($"{reason}. The booking {booking.Reference} of the account {booking.Account.Text} was not made.");
        return new BookingAnswer.TryAgainLater(reason);
    }
}
