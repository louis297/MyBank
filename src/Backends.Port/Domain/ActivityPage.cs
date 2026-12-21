using MyBank.Primitives;

namespace MyBank.Backends.Port.Domain;

/// <summary>
/// One answer to "the activity after this position" (CH2 R18 and R23): at most 200 items, the position after them,
/// and, on the last page, the backend's balance as at that page. The balance is there exactly when the page is the
/// last. The position is none only when the page is the last and has no item.
/// </summary>
public sealed record ActivityPage
{
    public const int MaxItems = 200;

    private ActivityPage(IReadOnlyList<ActivityItem> items, IntakePosition? position, bool isLast, Money? balance)
    {
        Items = items;
        Position = position;
        IsLast = isLast;
        Balance = balance;
    }

    public IReadOnlyList<ActivityItem> Items { get; }

    /// <summary>The position after the last item, or none.</summary>
    public IntakePosition? Position { get; }

    public bool IsLast { get; }

    /// <summary>The backend's balance for the account, on the last page only.</summary>
    public Money? Balance { get; }

    /// <summary>The page. Throws when it is outside the form above.</summary>
    public static ActivityPage Of(IReadOnlyList<ActivityItem> items, IntakePosition? position, bool isLast, Money? balance)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count > MaxItems)
        {
            throw new ArgumentException($"A page has at most {MaxItems} items.", nameof(items));
        }

        if (isLast != balance is not null)
        {
            throw new ArgumentException("A page has the balance exactly when it is the last.", nameof(balance));
        }

        if (position is null && !(isLast && items.Count == 0))
        {
            throw new ArgumentException("A page has a position unless it is the last and has no item.", nameof(position));
        }

        return new ActivityPage([.. items], position, isLast, balance);
    }
}
