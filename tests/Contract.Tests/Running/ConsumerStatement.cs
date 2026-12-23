using System.Net;
using System.Xml;
using System.Xml.Linq;

namespace MyBank.Contract.Tests;

/// <summary>The reference consumer does not take a statement: the bank broke a rule of an end-of-day statement (CH8 R32). It fails the test.</summary>
public sealed class StatementRefusedException(string message) : Exception(message);

/// <summary>A balance of a statement as it was written: an amount with no sign, and its indicator.</summary>
public sealed record ConsumerBalance(string Amount, string Currency, string Indicator, string Date)
{
    /// <summary>The balance with its sign.</summary>
    public decimal Signed => Indicator switch
    {
        "CRDT" => ConsumerPage.Number(Amount),
        "DBIT" => -ConsumerPage.Number(Amount),
        _ => throw new StatementRefusedException($"a balance has the indicator {Indicator}"),
    };

    public override string ToString() => $"{Indicator} {Amount} {Currency}";
}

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
    IReadOnlyList<ConsumerStatedEntry> Entries)
{
    private static readonly XNamespace Camt = "urn:iso:std:iso:20022:tech:xsd:camt.053.001.08";

    /// <summary>Whether another statement says the same in every element that is read here.</summary>
    public bool SaysTheSameAs(ConsumerStatement other) => this with { Entries = other.Entries } == other && Entries.SequenceEqual(other.Entries);

    /// <summary>
    /// The statement in a body, or null when the body is no document of the message. An element that is not known here is
    /// passed over. One that every statement has and this one lacks is refused, in the words of the caller.
    /// </summary>
    public static ConsumerStatement? Read(byte[] body, Func<string, StatementRefusedException> refused)
    {
        XElement root;
        try
        {
            // The reader's own settings take no document type declaration.
            using var stream = new MemoryStream(body, writable: false);
            using var reader = XmlReader.Create(stream);
            root = XDocument.Load(reader).Root!;
        }
        catch (XmlException)
        {
            return null;
        }

        if (root.Name != Camt + "Document")
        {
            return null;
        }

        var header = Needed(root, "BkToCstmrStmt/GrpHdr");
        var statement = Needed(root, "BkToCstmrStmt/Stmt");
        return new ConsumerStatement(
            Needed(header, "MsgId").Value,
            Needed(header, "CreDtTm").Value,
            Needed(statement, "Id").Value,
            Needed(statement, "Acct/Id/Othr/Id").Value,
            Needed(statement, "Acct/Ccy").Value,
            BalanceOf("OPBD"),
            BalanceOf("CLBD"),
            [.. statement.Elements(Camt + "Ntry").Select(EntryOf)]);

        ConsumerBalance BalanceOf(string code)
        {
            var balance = statement.Elements(Camt + "Bal").FirstOrDefault(one => At(one, "Tp/CdOrPrtry/Cd")?.Value == code) ?? throw refused($"it has no balance {code}");
            return new ConsumerBalance(Needed(balance, "Amt").Value, CurrencyOf(balance), Needed(balance, "CdtDbtInd").Value, Needed(balance, "Dt/Dt").Value);
        }

        ConsumerStatedEntry EntryOf(XElement entry)
        {
            var direction = Needed(entry, "CdtDbtInd").Value;
            var details = At(entry, "NtryDtls/TxDtls");
            var party = direction == "CRDT" ? "Dbtr" : "Cdtr";
            var name = At(details, $"RltdPties/{party}/Pty/Nm")?.Value;
            var account = At(details, $"RltdPties/{party}Acct/Id/Othr/Id")?.Value;
            var returnOf = details?.Elements(Camt + "Refs").Elements(Camt + "Prtry").FirstOrDefault(one => At(one, "Tp")?.Value == "returnOf");
            return new ConsumerStatedEntry(
                new ConsumerEntry(
                    Needed(entry, "AcctSvcrRef").Value,
                    direction,
                    Needed(entry, "Amt").Value,
                    CurrencyOf(entry),
                    Needed(entry, "BookgDt/Dt").Value,
                    Needed(entry, "ValDt/Dt").Value,
                    Needed(entry, "BkTxCd/Prtry/Cd").Value,
                    At(details, "Refs/EndToEndId")?.Value,
                    name is not null && account is not null ? new ConsumerCounterparty(name, account) : null,
                    At(details, "RmtInf/Ustrd")?.Value,
                    At(returnOf, "Ref")?.Value,
                    At(details, "RtrInf/Rsn/Cd")?.Value),
                Needed(entry, "Sts/Cd").Value,
                At(entry, "RvslInd") is { } reversal && XmlConvert.ToBoolean(reversal.Value.Trim()));
        }

        string CurrencyOf(XElement holder) => (string?)Needed(holder, "Amt").Attribute("Ccy") ?? throw refused("an amount has no currency");

        XElement Needed(XElement from, string path) => At(from, path) ?? throw refused($"it has no {path} in {from.Name.LocalName}");
    }

    /// <summary>The first element at the path of tags below another, or null.</summary>
    private static XElement? At(XElement? from, string path) => path.Split('/').Aggregate(from, (at, tag) => at?.Element(Camt + tag));
}

/// <summary>
/// What a request for a statement got: a statement, with the bytes it came in; an error, with its status and its kind; or
/// a failure, which is no response at all or one that no bank wrote.
/// </summary>
public sealed record Stated(HttpStatusCode? Status, string? Kind, ConsumerStatement? Statement, byte[] Body, string Text)
{
    public override string ToString() => $"{(Status is { } status ? (int)status : "no response")} {Text}";
}
