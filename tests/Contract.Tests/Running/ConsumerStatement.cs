using System.Net;

namespace MyBank.Contract.Tests;

/// <summary>The reference consumer does not take a statement: the bank broke a rule of an end-of-day statement (CH8 R32). It fails the test.</summary>
public sealed class StatementRefusedException(string message) : Exception(message);

/// <summary>A balance of a statement as it was written: an amount with no sign, and its indicator.</summary>
public sealed record ConsumerBalance(string Amount, string Currency, string Indicator, string Date);

/// <summary>
/// An entry of a statement: what the feed says of an entry, read from the elements that the description gives for it,
/// and what only a statement says.
/// </summary>
public sealed record ConsumerStatedEntry(ConsumerEntry Entry, string Status, bool IsReversal);

/// <summary>A statement as the reference consumer reads it: the elements it knows by their tags, as they were written.</summary>
public sealed record ConsumerStatement(
    string MessageId,
    string CreatedDateTime,
    string StatementId,
    string Account,
    string Currency,
    ConsumerBalance Opening,
    ConsumerBalance Closing,
    IReadOnlyList<ConsumerStatedEntry> Entries);

/// <summary>
/// What a request for a statement got: a statement, with the bytes it came in; an error, with its status and its kind; or
/// a failure, which is no response at all or one that no bank wrote.
/// </summary>
public sealed record Stated(HttpStatusCode? Status, string? Kind, ConsumerStatement? Statement, byte[] Body, string Text)
{
    public override string ToString() => $"{(Status is { } status ? (int)status : "no response")} {Text}";
}
