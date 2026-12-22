using System.Text.Json;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Fineract;

/// <summary>
/// What one entry of Fineract's journal becomes on the port (CH9 R15 to R19). It is given the entry and gives an item
/// back, and reaches nothing: an item is made from one journal entry and from nothing else.
/// </summary>
internal static class JournalItem
{
    /// <summary>The item, or null for an entry of zero, which is no activity (R18).</summary>
    public static ActivityItem? Of(long entryId, JsonElement entry) => new UnreadableItem("not built", null);
}
