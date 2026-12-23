using MyBank.Channels.Domain;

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

    /// <summary>The whole document, in UTF-8 with no byte order mark. Throws for a text that XML 1.0 cannot hold.</summary>
    public static byte[] Write(Statement statement) => throw new NotImplementedException();
}
