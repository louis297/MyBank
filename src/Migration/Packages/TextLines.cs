using System.Text;

namespace MyBank.Migration.Packages;

/// <summary>A line of a file of a package, and where it stands.</summary>
internal sealed record TextLine(Place At, string Text);

/// <summary>MG9 R10 and R15: the lines of a file: text in UTF-8 with no byte order mark, in which every line ends with a line feed.</summary>
internal static class TextLines
{
    private const byte LineFeed = (byte)'\n';

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static IReadOnlyList<TextLine> Of(string file, byte[] bytes)
    {
        var lines = new List<TextLine>();
        for (var start = 0; start < bytes.Length;)
        {
            var at = new Place(file, lines.Count + 1);
            var end = Array.IndexOf(bytes, LineFeed, start);
            if (end < 0)
            {
                throw at.Refused("it does not end with a line feed.");
            }

            if (start == 0 && bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
            {
                throw at.Refused("the file begins with a byte order mark.");
            }

            lines.Add(new TextLine(at, Decoded(at, bytes.AsSpan(start, end - start))));
            start = end + 1;
        }

        return lines;
    }

    private static string Decoded(Place at, ReadOnlySpan<byte> line)
    {
        try
        {
            return Strict.GetString(line);
        }
        catch (DecoderFallbackException)
        {
            throw at.Refused("it is no text in UTF-8.");
        }
    }
}
