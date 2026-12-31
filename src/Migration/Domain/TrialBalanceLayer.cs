namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>trial-balance</c> (MG5 R31): the balance of each GL account of the control totals against the core's trial balance as the books stand. Which GL
/// account is which it knows from the core and from the settings, and from nothing of the mapping. A balance of the core is taken on the side that the control
/// total names, so one that lies on the other side is below zero.
/// </summary>
internal static class TrialBalanceLayer
{
    public static Layer Of(Package package, LoadedCore core) => throw new NotImplementedException();
}
