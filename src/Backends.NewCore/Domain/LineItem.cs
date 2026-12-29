using MyBank.Backends.Port.Domain;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Backends.NewCore.Domain;

/// <summary>
/// What a posting line of an account becomes on the port (MG1 R10 to R14): a line of a reversal an undoing, and any other a movement, of the kind and the
/// direction that its posting kind and its side say, or an unreadable item. An item is made from one line and from nothing else.
/// </summary>
internal static class LineItem
{
    /// <summary>The name of the backend in every source reference (R4).</summary>
    public const string Backend = "newcore";

    /// <summary>The item of the line. No line is left out.</summary>
    public static ActivityItem Of(AccountLine line) => throw new NotImplementedException();
}
