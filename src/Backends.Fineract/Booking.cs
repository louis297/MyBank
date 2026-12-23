using System.Buffers;
using System.Text.Json;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>
/// Asks Fineract for one booking (CH4 R35 to R39): a savings transaction whose external id is the booking reference. It
/// looks for the reference before it writes, so a booking that was made is found and is not made again.
/// </summary>
internal sealed class Booking(FineractClient client, FineractReads reads, Action<string> error)
{
    /// <summary>How many writes one call sends at most (R39).</summary>
    private const int MostWrites = 3;

    private const string InsufficientBalance = "error.msg.savingsaccount.transaction.insufficient.account.balance";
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
            return ForAPerson($"The booking {booking.Reference} cannot be made: Fineract has no account {booking.Account}");
        }

        if (account.Balance.Currency != booking.Amount.Currency)
        {
            return ForAPerson(
                $"The booking {booking.Reference} cannot be made: it is in {booking.Amount.Currency}, and the account {booking.Account} is in {account.Balance.Currency}");
        }

        var body = Body(booking, await reads.BusinessDate(cancellationToken), await reads.MoneyTransfer(cancellationToken));
        return await Write(booking, body, cancellationToken);
    }

    /// <summary>
    /// The look (R36): booked, when Fineract holds the booking under its reference, undone or not; try again later, when
    /// the reference holds something else; and null, when the reference is not there.
    /// </summary>
    private async Task<BookingAnswer?> Look(BookingRequest booking, CancellationToken cancellationToken)
    {
        switch (await reads.Booked(booking.Account, booking.Reference, cancellationToken))
        {
            case FineractResponse.Refusal refusal when FineractReads.IsNoSuchReference(refusal):
                return null;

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

            if (booking.Direction == Direction.Debit && refusal.EntryCodes.Contains(InsufficientBalance))
            {
                // An earlier write of this booking may have been booked since the look, and be what took the money.
                return await Look(booking, cancellationToken) ?? new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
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
