using System.Collections.Concurrent;
using System.Reflection;
using System.Xml;
using System.Xml.Schema;

namespace MyBank.Testing;

/// <summary>
/// The schemas of ISO 20022's messages that the tests hold a document to (CH8 R30). Each is the file that ISO 20022
/// publishes, unchanged, under Iso20022/.
/// </summary>
public static class Iso20022Schema
{
    private static readonly ConcurrentDictionary<string, XmlSchemaSet?> Schemas = new(StringComparer.Ordinal);

    /// <summary>Whether the schema of the message, such as camt.053.001.08, is here.</summary>
    public static bool Holds(string message) => Of(message) is not null;

    /// <summary>
    /// Every reason why the document is not valid under the message's schema, and none when it is. A message whose
    /// schema is not here is a reason too. Reads nothing but the document and the schema.
    /// </summary>
    public static IReadOnlyList<string> Faults(string message, byte[] document)
    {
        if (Of(message) is not { } schemas)
        {
            return [$"there is no schema here of the message {message}"];
        }

        var faults = new List<string>();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ValidationType = ValidationType.Schema,
            Schemas = schemas,
        };

        // An element that the schema says nothing of is a warning, and not an error: a root in another namespace.
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, found) => faults.Add($"line {found.Exception.LineNumber}: {found.Message}");
        try
        {
            using var stream = new MemoryStream(document, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                // Reading is what validates.
            }
        }
        catch (XmlException error)
        {
            faults.Add($"not a document that can be read: {error.Message}");
        }

        return faults;
    }

    private static XmlSchemaSet? Of(string message) => Schemas.GetOrAdd(message, Read);

    private static XmlSchemaSet? Read(string message)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"iso20022/{message}.xsd");
        if (stream is null)
        {
            return null;
        }

        var schemas = new XmlSchemaSet { XmlResolver = null };
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        schemas.Add(targetNamespace: null, reader);
        schemas.Compile();
        return schemas;
    }
}
