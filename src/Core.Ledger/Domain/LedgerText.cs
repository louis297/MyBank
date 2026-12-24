using System.Buffers;
using System.Text;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// A text for a person, as the ledger keeps one (CL3 R8 and R11). Its length is counted in Unicode code points, as ADR 0006 point 58
/// counts one.
/// </summary>
internal static class LedgerText
{
    /// <summary>Whether it is 1 to so many characters, none of them a control character, and none half of one.</summary>
    public static bool IsText(string? text, int longest)
    {
        var rest = text.AsSpan();
        var length = 0;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var units) != OperationStatus.Done || Rune.IsControl(rune) || ++length > longest)
            {
                return false;
            }

            rest = rest[units..];
        }

        return length > 0;
    }
}
