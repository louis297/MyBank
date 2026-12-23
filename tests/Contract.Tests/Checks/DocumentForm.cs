using System.Text;
using System.Xml;
using MyBank.Testing;

namespace MyBank.Contract.Tests;

/// <summary>
/// The form of a result that is a document (CH8 R3): one XML document in UTF-8, valid under ISO's schema of its
/// message, with nothing in it that the description does not list. An example is held to it, and so is a response.
/// </summary>
public static class DocumentForm
{
    /// <summary>What the paths of the element list are below.</summary>
    private const string Top = "Document/BkToCstmrStmt/";

    private const string Statement = "Document/BkToCstmrStmt/Stmt";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Everything wrong with the document as the result of the operation.</summary>
    public static IReadOnlyList<string> Faults(Operation operation, byte[] document)
    {
        try
        {
            StrictUtf8.GetCharCount(document);
        }
        catch (DecoderFallbackException)
        {
            return ["not text in UTF-8"];
        }

        var faults = new List<string>();
        if (document.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            faults.Add("a byte order mark before the document");
        }

        var read = Read(document);
        faults.AddRange(read.Faults);
        faults.AddRange(Iso20022Schema.Faults(operation.ResultMessage ?? "(none)", document)
            .Select(fault => $"not valid under {operation.ResultMessage}: {fault}"));
        faults.AddRange(read.Paths.Except(operation.ResultElements)
            .Select(path => $"the element {path}, which x-iso20022-elements does not list"));
        return faults;
    }

    /// <summary>
    /// The paths of the document's elements that have no child element, each once, below Document/BkToCstmrStmt. Of a
    /// document that cannot be read to its end, those that were read.
    /// </summary>
    public static IReadOnlyList<string> Paths(byte[] document) => Read(document).Paths;

    private static (IReadOnlyList<string> Paths, IReadOnlyList<string> Faults) Read(byte[] document)
    {
        var paths = new List<string>();
        var faults = new List<string>();
        var open = new List<string>();
        var statements = 0;
        var leaf = false;
        var declared = false;
        try
        {
            using var stream = new MemoryStream(document, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.XmlDeclaration:
                        declared = true;
                        if (!string.Equals(reader.GetAttribute("encoding"), "UTF-8", StringComparison.OrdinalIgnoreCase))
                        {
                            faults.Add($"the declaration says {reader.Value}, and not the encoding UTF-8");
                        }

                        break;
                    case XmlNodeType.Comment:
                        faults.Add("a comment");
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        faults.Add($"a processing instruction, {reader.Name}");
                        break;
                    case XmlNodeType.Element:
                        open.Add(reader.LocalName);
                        var path = string.Join('/', open);
                        statements += path == Statement ? 1 : 0;
                        if (reader.Prefix.Length > 0)
                        {
                            faults.Add($"the prefix {reader.Prefix} on the element {path}");
                        }

                        leaf = true;
                        var empty = reader.IsEmptyElement;
                        faults.AddRange(Attributes(reader, path));
                        if (empty)
                        {
                            End();
                        }

                        break;
                    case XmlNodeType.EndElement:
                        End();
                        break;
                }
            }

            if (statements != 1)
            {
                faults.Add($"{statements} elements {Statement}, and not one");
            }
        }
        catch (XmlException)
        {
            // The schema's own reading says why the document cannot be read.
        }

        if (!declared)
        {
            faults.Insert(0, "no XML declaration at its beginning");
        }

        return ([.. paths.Distinct()], faults);

        void End()
        {
            if (leaf)
            {
                var path = string.Join('/', open);
                paths.Add(path.StartsWith(Top, StringComparison.Ordinal) ? path[Top.Length..] : path);
            }

            leaf = false;
            open.RemoveAt(open.Count - 1);
        }
    }

    /// <summary>The attributes that a document does not have: any but the namespace on its root and Ccy on an amount.</summary>
    private static IEnumerable<string> Attributes(XmlReader reader, string path)
    {
        var amount = reader.LocalName == "Amt";
        var root = reader.Depth == 0;
        while (reader.MoveToNextAttribute())
        {
            if (!(root && reader.Name == "xmlns") && !(amount && reader.Name == "Ccy"))
            {
                yield return $"the attribute {reader.Name} on the element {path}";
            }
        }

        reader.MoveToElement();
    }
}
