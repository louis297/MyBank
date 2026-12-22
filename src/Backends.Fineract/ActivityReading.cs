using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Fineract;

/// <summary>Makes a page of the port from an account's journal (CH9 R14 and R20 to R23).</summary>
internal sealed class ActivityReading(FineractReads reads)
{
    public async Task<ActivityAnswer> After(AccountNumber number, JournalPosition? position, CancellationToken cancellationToken)
    {
        if (await reads.Account(number, cancellationToken) is not { } account)
        {
            return new ActivityAnswer.UnknownAccount();
        }

        var controlAccount = await reads.ControlAccount(account, cancellationToken);
        var entries = await EntriesAfter(account, controlAccount, position, cancellationToken);
        var end = entries.Count == 0 ? position : new JournalPosition((position?.Place ?? 0) + entries.Count, entries[^1].Id);
        var isLast = entries.Count < ActivityPage.MaxItems;
        return new ActivityAnswer.Found(ActivityPage.Of(Items(entries), end?.ToIntakePosition(), isLast, isLast ? account.Balance : null));
    }

    /// <summary>Up to 200 entries after the position. The read begins at the entry the position names, the anchor (R21).</summary>
    private async Task<IReadOnlyList<JournalEntry>> EntriesAfter(FineractAccount account, long controlAccount, JournalPosition? position, CancellationToken cancellationToken)
    {
        if (position is null)
        {
            return await reads.Entries(account, controlAccount, offset: 0, ActivityPage.MaxItems, cancellationToken);
        }

        var entries = await reads.Entries(account, controlAccount, position.Place - 1, ActivityPage.MaxItems + 1, cancellationToken);
        return entries.Count > 0 && entries[0].Id == position.EntryId
            ? [.. entries.Skip(1)]
            : throw new UnreachableException("the intake position no longer holds");
    }

    /// <summary>The items of the entries, in their order. An entry of zero is none, and still has its place (R18).</summary>
    private static List<ActivityItem> Items(IReadOnlyList<JournalEntry> entries) =>
        [.. entries.Select(entry => JournalItem.Of(entry.Id, entry.Json)).OfType<ActivityItem>()];
}
