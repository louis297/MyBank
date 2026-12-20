namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R10: when interest is due. Every product posts interest monthly, and Fineract dates the interest of a month
/// the first day of the next month.
/// </summary>
public static class Interest
{
    /// <summary>Interest is due on the first day of a calendar month, and on no other date.</summary>
    public static bool IsDue(DateOnly date) => throw new NotImplementedException();
}

/// <summary>
/// LG4 R10: an account as <c>GET /savingsaccounts</c> lists it: Fineract's id, whether it is active, and the date it
/// was activated, when it was.
/// </summary>
public sealed record ListedAccount(long Id, bool Active, DateOnly? ActivatedOn)
{
    /// <summary>It is posted interest on <paramref name="date"/> only when it is active and was activated before it.</summary>
    public bool IsPosted(DateOnly date) => throw new NotImplementedException();
}
