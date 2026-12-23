using System.Text;
using System.Xml;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Payments.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Statements;

/// <summary>
/// A statement as ISO 20022's bank-to-customer statement, camt.053.001.08, written by hand (CH8 R3 to R6 and R27): the
/// elements of the element list in docs/contracts/v1/openapi.yaml, in the order of the message's schema, and no other.
/// It is a function of the statement: it reads no clock and makes no id, and the same statement gives the same bytes.
/// </summary>
public static class StatementDocument
{
    /// <summary>The media type of the document.</summary>
    public const string MediaType = "application/xml";

    /// <summary>The namespace of the message, which is the default namespace of the document.</summary>
    public const string Namespace = "urn:iso:std:iso:20022:tech:xsd:camt.053.001.08";

    /// <summary>
    /// The form of the document: the same line ends on every machine, a text that keeps its own, and a character that XML
    /// 1.0 does not have refused.
    /// </summary>
    private static readonly XmlWriterSettings Form = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = true,
        NewLineChars = "\n",
        NewLineHandling = NewLineHandling.Entitize,
        CheckCharacters = true,
    };

    /// <summary>The whole document, in UTF-8 with no byte order mark. Throws for a text that XML 1.0 cannot hold.</summary>
    public static byte[] Write(Statement statement)
    {
        using var document = new MemoryStream();
        using (var writer = XmlWriter.Create(document, Form))
        {
            writer.WriteStartDocument();
            Within(writer, "Document", () => Within(writer, "BkToCstmrStmt", () =>
            {
                Within(writer, "GrpHdr", () =>
                {
                    Text(writer, "MsgId", statement.Day.StatementId);
                    Text(writer, "CreDtTm", InstantText.Of(statement.Day.EndedAt));
                });
                Within(writer, "Stmt", () => Write(writer, statement));
            }));
        }

        return document.ToArray();
    }

    private static void Write(XmlWriter writer, Statement statement)
    {
        Text(writer, "Id", statement.Day.StatementId);
        Within(writer, "Acct", () =>
        {
            Text(writer, "Id/Othr/Id", statement.Account.Text);
            Text(writer, "Ccy", statement.Currency.Code);
        });
        Balance(writer, "OPBD", statement.Day.OpeningBalance, statement.Day.Date);
        Balance(writer, "CLBD", statement.Day.ClosingBalance, statement.Day.Date);
        foreach (var entry in statement.Entries)
        {
            Within(writer, "Ntry", () => Entry(writer, entry));
        }
    }

    private static void Balance(XmlWriter writer, string code, Money balance, BusinessDate date) => Within(writer, "Bal", () =>
    {
        var written = IndicatedBalance.Of(balance);
        Text(writer, "Tp/CdOrPrtry/Cd", code);
        Amount(writer, written.Amount);
        Text(writer, "CdtDbtInd", EntryBody.DirectionWord(written.Direction));
        Text(writer, "Dt/Dt", date.ToString());
    });

    private static void Entry(XmlWriter writer, StatedEntry stated)
    {
        var entry = stated.Served;
        Amount(writer, entry.Amount);
        Text(writer, "CdtDbtInd", EntryBody.DirectionWord(entry.Direction));
        Text(writer, "RvslInd", stated.MadeFrom == EntryOrigin.Undoing ? "true" : null);
        Text(writer, "Sts/Cd", "BOOK");
        Text(writer, "BookgDt/Dt", entry.BookingDate.ToString());
        Text(writer, "ValDt/Dt", entry.ValueDate.ToString());
        Text(writer, "AcctSvcrRef", entry.EntryId);
        Text(writer, "BkTxCd/Prtry/Cd", EntryBody.KindWord(entry.Kind));
        if ((entry.EndToEndId ?? entry.ReturnOf ?? entry.Reference ?? entry.ReturnReason) is not null || entry.Counterparty is not null)
        {
            Within(writer, "NtryDtls", () => Within(writer, "TxDtls", () => Details(writer, entry)));
        }
    }

    /// <summary>What the entry carries beyond its movement, each part only when the entry has it.</summary>
    private static void Details(XmlWriter writer, ServedEntry entry)
    {
        if ((entry.EndToEndId ?? entry.ReturnOf) is not null)
        {
            Within(writer, "Refs", () =>
            {
                Text(writer, "EndToEndId", entry.EndToEndId);
                if (entry.ReturnOf is { } returned)
                {
                    Within(writer, "Prtry", () =>
                    {
                        Text(writer, "Tp", "returnOf");
                        Text(writer, "Ref", returned);
                    });
                }
            });
        }

        if (entry.Counterparty is { } other)
        {
            Within(writer, "RltdPties", () => Party(writer, entry.Direction == Direction.Credit ? "Dbtr" : "Cdtr", other));
        }

        Text(writer, "RmtInf/Ustrd", entry.Reference);
        Text(writer, "RtrInf/Rsn/Cd", entry.ReturnReason);
    }

    /// <summary>The other side of the payment: the debtor of a credit entry, and the creditor of a debit entry (R6).</summary>
    private static void Party(XmlWriter writer, string role, Counterparty other)
    {
        Text(writer, $"{role}/Pty/Nm", other.Name);
        Text(writer, $"{role}Acct/Id/Othr/Id", other.Account);
    }

    private static void Amount(XmlWriter writer, Money amount)
    {
        writer.WriteStartElement("Amt", Namespace);
        writer.WriteAttributeString("Ccy", amount.Currency.Code);
        writer.WriteString(amount.ToString());
        writer.WriteEndElement();
    }

    /// <summary>The element, and in it what the content writes.</summary>
    private static void Within(XmlWriter writer, string name, Action content)
    {
        writer.WriteStartElement(name, Namespace);
        content();
        writer.WriteEndElement();
    }

    /// <summary>A text at the end of a path of elements that hold nothing else, or nothing at all when there is no text.</summary>
    private static void Text(XmlWriter writer, string path, string? text)
    {
        if (text is null)
        {
            return;
        }

        var names = path.Split('/');
        foreach (var name in names)
        {
            writer.WriteStartElement(name, Namespace);
        }

        writer.WriteString(text);
        foreach (var _ in names)
        {
            writer.WriteEndElement();
        }
    }
}
