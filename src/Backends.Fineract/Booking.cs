using System.Buffers;
using System.Text.Json;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>
/// Asks Fineract for one booking (CH4 R35 to R39): a savings transaction whose external id is the booking reference. It
/// looks for the reference before it writes, so a booking that was made is found and is not made again. What Fineract
/// will not book for a reason of the bank's business is refused with that reason (CH10 R7), and gives no line for the log.
/// </summary>
internal sealed class Booking(FineractClient client, FineractReads reads, Action<string> error)
{
    /// <summary>How many writes one call sends at most (R39).</summary>
    private const int MostWrites = 3;

    // The entries by which Fineract refuses a write for good, or for now (LG6 R9, R71 and R72).
    private const string InsufficientBalance = "error.msg.savingsaccount.transaction.insufficient.account.balance";
    private const string NotActive = "error.msg.savingsaccount.transaction.account.is.not.active";
    private const string Blocked = "error.msg.saving.account.blocked.transaction.not.allowed";
    private const string DebitsBlocked = "error.msg.savings.account.debit.transaction.not.allowed";
    private const string CreditsBlocked = "error.msg.savings.account.credit.transaction.not.allowed";

    private const string ConcurrentWrite = "error.msg.platform.service.query.conflict";
    private const string IntegrityIssue = "error.msg.data.integrity.issue";

    /// <summary>Throws <see cref="UnreachableException"/> when a read gave no answer that can be used.</summary>
    public async Task<BookingAnswer> Book(BookingRequest booking, CancellationToken cancellationToken)
    {
        if (await Look(booking, cancellationToken) is { } known)
        {
            return known;
        }

        // R37: the currency of the account decides what Fineract would make of the number, so it is read before the write.
        if (await reads.Account(booking.Account, cancellationToken) is not { } account)
        {
            return new BookingAnswer.Refused(RefusalReason.UnknownAccount);
        }

        if (account.Balance.Currency != booking.Amount.Currency)
        {
            return new BookingAnswer.Refused(RefusalReason.CurrencyDiffers);
        }

        var body = Body(booking, await reads.BusinessDate(cancellationToken), await reads.MoneyTransfer(cancellationToken));
        return await Write(booking, body, cancellationToken);
    }

    /// <summary>
    /// The look (R36): booked, when Fineract holds the booking under its reference, undone or not; try again later, when
    /// the reference holds something else; refused, when Fineract does not have the account; and null, when the reference
    /// is not there.
    /// </summary>
    private async Task<BookingAnswer?> Look(BookingRequest booking, CancellationToken cancellationToken)
    {
        switch (await reads.Booked(booking.Account, booking.Reference, cancellationToken))
        {
            case FineractResponse.Refusal refusal when FineractReads.IsNoSuchReference(refusal):
                return null;

            case FineractResponse.Refusal refusal when FineractReads.IsNoSuchAccount(refusal):
                return new BookingAnswer.Refused(RefusalReason.UnknownAccount);

            case FineractResponse.Refusal refusal:
                return ForAPerson(refusal.Unreachable().Message);

            case FineractResponse.Answer answer:
                var held = Wire.Member(answer.Body, "amount") is { } member && Wire.TryNumber(member, out var amount) ? amount : (decimal?)null;
                return Wire.Text(answer.Body, "transactionType", "code") == TypeOf(booking.Direction)
                    && held == booking.Amount.Amount
                    && Wire.Text(answer.Body, "currency", "code") == booking.Amount.Currency.Code
                        ? new BookingAnswer.Booked()
                        : ForAPerson($"The booking reference {booking.Reference} holds another booking in Fineract than the one of {booking.Amount.ToLogText()} that was asked for");

            case var other:
                throw new InvalidOperationException($"The client gave a response of the kind {other.GetType().Name}.");
        }
    }

    /// <summary>Sends the write, again after a conflict, and reads its answer (R38, R39).</summary>
    private async Task<BookingAnswer> Write(BookingRequest booking, byte[] body, CancellationToken cancellationToken)
    {
        for (var write = 1; ; write++)
        {
            FineractResponse response;
            try
            {
                response = await client.Post(
                    $"/savingsaccounts/external-id/{booking.Account}/transactions",
                    "command=" + CommandOf(booking.Direction),
                    body,
                    cancellationToken);
            }
            catch (UnreachableException unreachable) when (unreachable.WasAnswered)
            {
                return ForAPerson(unreachable.Message);
            }

            if (response is not FineractResponse.Refusal refusal)
            {
                return new BookingAnswer.Booked();
            }

            if (ReasonOf(refusal, booking.Direction) is { } reason)
            {
                // An earlier write of this booking may have been booked since the look, and be what took the money, or have come
                // before the account was closed or blocked.
                return await Look(booking, cancellationToken) ?? new BookingAnswer.Refused(reason);
            }

            if (refusal.EntryCodes.Contains(FineractReads.NoSuchAccount))
            {
                return new BookingAnswer.Refused(RefusalReason.UnknownAccount);
            }

            switch (refusal.Code)
            {
                case ConcurrentWrite when write < MostWrites:
                    continue;

                case ConcurrentWrite:
                    return new BookingAnswer.TryAgainLater($"{refusal.Unreachable().Message}, {MostWrites} times");

                case IntegrityIssue:
                    // Another call may have booked the reference since the look.
                    return await Look(booking, cancellationToken) ?? new BookingAnswer.TryAgainLater(refusal.Unreachable().Message);

                default:
                    return ForAPerson(refusal.Unreachable().Message);
            }
        }
    }

    /// <summary>
    /// Why the account does not take a write, or null when the refusal says no such thing (CH10 R7). What Fineract says of one
    /// direction means nothing for the other, and is not guessed at.
    /// </summary>
    private static RefusalReason? ReasonOf(FineractResponse.Refusal refusal, Direction direction)
    {
        bool Says(string entry) => refusal.EntryCodes.Contains(entry);
        var debit = direction == Direction.Debit;
        return debit && Says(InsufficientBalance) ? RefusalReason.InsufficientFunds
            : Says(NotActive) ? RefusalReason.AccountClosed
            : Says(Blocked) || Says(debit ? DebitsBlocked : CreditsBlocked) ? RefusalReason.AccountBlocked
            : null;
    }

    /// <summary>Try again later, with a line at level Error: nothing here gets better by itself.</summary>
    private BookingAnswer.TryAgainLater ForAPerson(string reason)
    {
        error(reason);
        return new BookingAnswer.TryAgainLater(reason);
    }

    private static string CommandOf(Direction direction) => direction == Direction.Debit ? "withdrawal" : "deposit";

    private static string TypeOf(Direction direction) => "savingsAccountTransactionType." + CommandOf(direction);

    /// <summary>The six members of a write (R38). The amount is written as Money writes it, so Fineract has nothing to round.</summary>
    private static byte[] Body(BookingRequest booking, BusinessDate date, long paymentType)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("transactionDate", date.ToString());
            json.WritePropertyName("transactionAmount");
            json.WriteRawValue(booking.Amount.ToString());
            json.WriteNumber("paymentTypeId", paymentType);
            json.WriteString("externalId", booking.Reference.Text);
            json.WriteString("dateFormat", "yyyy-MM-dd");
            json.WriteString("locale", "en");
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
