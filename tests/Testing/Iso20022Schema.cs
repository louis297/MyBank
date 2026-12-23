namespace MyBank.Testing;

/// <summary>
/// The schemas of ISO 20022's messages that the tests hold a document to (CH8 R30). Each is the file that ISO 20022
/// publishes, unchanged, under Iso20022/.
/// </summary>
public static class Iso20022Schema
{
    /// <summary>Whether the schema of the message, such as camt.053.001.08, is here.</summary>
    public static bool Holds(string message) => false;

    /// <summary>
    /// Every reason why the document is not valid under the message's schema, and none when it is. A message whose
    /// schema is not here is a reason too. Reads nothing but the document and the schema.
    /// </summary>
    public static IReadOnlyList<string> Faults(string message, byte[] document) => ["nothing is held to a schema yet"];
}
