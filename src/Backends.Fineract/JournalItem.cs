using System.Globalization;
using System.Text.Json;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>
/// What one entry of Fineract's journal becomes on the port (CH9 R15 to R19). It is given the entry and gives an item
/// back, and reaches nothing: an item is made from one journal entry and from nothing else.
/// A booking reference is not in the entry, and is added to the item after (CH4 R40).
/// </summary>
internal static class JournalItem
{
    private const string Types = "savingsAccountTransactionType.";
    private const int MostTransactionDigits = 18;

    /// <summary>
    /// For each type of transaction that moves money, the side of its first entry on the control account and the kind of
    /// the movement. An entry on the other side undoes the first (R15).
    /// </summary>
    private static readonly Dictionary<string, (Direction First, MovementKind Kind)> Movements = new(StringComparer.Ordinal)
    {
        [Types + "deposit"] = (Direction.Credit, MovementKind.Ordinary),
        [Types + "withdrawal"] = (Direction.Debit, MovementKind.Ordinary),
        [Types + "interestPosting"] = (Direction.Credit, MovementKind.Interest),
        [Types + "withholdTax"] = (Direction.Debit, MovementKind.Tax),
    };

    /// <summary>The item, or null for an entry of zero, which is no activity (R18).</summary>
    public static ActivityItem? Of(long entryId, JsonElement entry)
    {
        var own = SourceReference.Of(FineractBackend.BackendName, "J" + entryId.ToString(CultureInfo.InvariantCulture));
        var wrong = Wrong(entry, out var read);
        if (read is null)
        {
            return new UnreadableItem($"The journal entry {entryId.ToString(CultureInfo.InvariantCulture)} cannot be read: {wrong}.", own);
        }

        if (read.Amount == Money.Zero(read.Amount.Currency))
        {
            return null;
        }

        var transaction = SourceReference.Of(FineractBackend.BackendName, read.TransactionId);
        var (first, kind) = Movements[read.Type];
        return read.Side == first
            ? Movement.Of(transaction, read.Side, read.Amount, read.SubmittedOn, read.TransactionDate, kind)
            : Undoing.Of(own, transaction, read.SubmittedOn, read.TransactionDate);
    }

    /// <summary>
    /// The id of the transaction of a deposit or of a withdrawal, which are the ones a booking makes, and null for
    /// interest and for tax, which Fineract makes itself (CH4 R40).
    /// </summary>
    public static long? BookedTransaction(Movement movement) =>
        movement.Kind == MovementKind.Ordinary ? long.Parse(movement.Source.Id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture) : null;

    /// <summary>What makes the entry unreadable (R19), or null, with what was read of it.</summary>
    private static string? Wrong(JsonElement entry, out ReadEntry? read)
    {
        read = null;
        if (Wire.Member(entry, "transactionDetails") is not { ValueKind: JsonValueKind.Object } details)
        {
            return "it has no transactionDetails";
        }

        if (Wire.Text(details, "transactionType", "code") is not { } type)
        {
            return "its transactionDetails name no type of transaction";
        }

        if (!Movements.ContainsKey(type))
        {
            return $"its transaction is of the type {Shown(type)}, which the adapter does not know";
        }

        if (Wire.Text(entry, "entryType", "value") is not { } side || side is not ("CREDIT" or "DEBIT"))
        {
            return $"its side is {Shown(Wire.Text(entry, "entryType", "value"))}, neither CREDIT nor DEBIT";
        }

        if (Wire.Text(entry, "transactionId") is not { } transaction || !IsSavingsTransaction(transaction))
        {
            return $"its transactionId is not S and 1 to {MostTransactionDigits} digits";
        }

        if (Wire.Id(details, "transactionId") is not { } inDetails || transaction != "S" + inDetails.ToString(CultureInfo.InvariantCulture))
        {
            return "its transactionId is not the one of its transactionDetails";
        }

        if (!Currency.TryFromCode(Wire.Text(entry, "currency", "code"), out var currency))
        {
            return $"its currency is {Shown(Wire.Text(entry, "currency", "code"))}, which the bank does not know";
        }

        if (Wire.Member(entry, "amount") is not { } member || !Wire.TryNumber(member, out var number))
        {
            return "its amount is not a number that can be read";
        }

        if (number < 0m)
        {
            return "its amount is below zero";
        }

        if (!Money.TryOf(number, currency, out var amount))
        {
            return $"its amount does not fit {currency.Code}";
        }

        if (Wire.Date(entry, "transactionDate") is not { } transactionDate)
        {
            return "its transactionDate is no date";
        }

        if (Wire.Date(entry, "submittedOnDate") is not { } submittedOn)
        {
            return "its submittedOnDate is no date";
        }

        read = new ReadEntry(type, side == "CREDIT" ? Direction.Credit : Direction.Debit, transaction, amount, transactionDate, submittedOn);
        return null;
    }

    private static bool IsSavingsTransaction(string id) =>
        id.Length is > 1 and <= MostTransactionDigits + 1 && id[0] == 'S' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>A code of Fineract's, for a reason: as it is when it has the form of a code, and otherwise not at all.</summary>
    private static string Shown(string? code) => code switch
    {
        null => "missing",
        { Length: >= 1 and <= 100 } when code.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') => code,
        _ => "not a code",
    };

    private sealed record ReadEntry(string Type, Direction Side, string TransactionId, Money Amount, BusinessDate TransactionDate, BusinessDate SubmittedOn);
}
