using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>Makes a page of the port from an account's journal (CH9 R14 and R20 to R23).</summary>
internal sealed class ActivityReading(FineractReads reads, Action<string> warn)
{
    /// <summary>How often one call reads the end of the journal before it gives up on a picture that holds still (R23).</summary>
    private const int MostTries = 3;

    private readonly Action<string> _warn = warn;

    public async Task<ActivityAnswer> After(AccountNumber number, JournalPosition? position, CancellationToken cancellationToken)
    {
        if (await reads.Account(number, cancellationToken) is not { } account)
        {
            return new ActivityAnswer.UnknownAccount();
        }

        var controlAccount = await reads.ControlAccount(account, cancellationToken);
        for (var attempt = 1; attempt <= MostTries; attempt++)
        {
            var entries = await EntriesAfter(account, controlAccount, position, cancellationToken);
            var end = entries.Count == 0 ? position : new JournalPosition((position?.Place ?? 0) + entries.Count, entries[^1].Id);
            if (entries.Count == ActivityPage.MaxItems)
            {
                return Page(entries, end, balance: null);
            }

            // The end of the journal: the balance is read between two looks at it (R23).
            if (await reads.Account(number, cancellationToken) is not { } now)
            {
                return new ActivityAnswer.UnknownAccount();
            }

            if (!await HasGrown(account, controlAccount, end, cancellationToken))
            {
                return Page(entries, end, now.Balance);
            }

            if (entries.Count > 0)
            {
                return Page(entries, end, balance: null);
            }
        }

        throw new UnreachableException($"The activity and the balance did not hold still in {MostTries} tries");
    }

    /// <summary>The page. It is the last exactly when it has the balance.</summary>
    private static ActivityAnswer.Found Page(IReadOnlyList<JournalEntry> entries, JournalPosition? end, Money? balance) =>
        new(ActivityPage.Of(Items(entries), end?.ToIntakePosition(), isLast: balance is not null, balance));

    /// <summary>The second look: whether the journal has an entry after its end as the page found it (R23).</summary>
    private async Task<bool> HasGrown(FineractAccount account, long controlAccount, JournalPosition? end, CancellationToken cancellationToken)
    {
        if (end is null)
        {
            return (await reads.Ids(account, controlAccount, offset: 0, limit: 1, cancellationToken)).Count > 0;
        }

        var ids = await reads.Ids(account, controlAccount, end.Place - 1, limit: 2, cancellationToken);
        return ids.Count > 0 && ids[0] == end.EntryId
            ? ids.Count > 1
            : throw new UnreachableException("the intake position no longer holds");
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
