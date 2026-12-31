namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>accrued-interest</c> (MG5 R32): what each account of the package had earned against its opening accrued interest in the core, and their sum against the
/// control total. Both sides are the legacy core's own figure, read by two programs: the layer shows that it came whole, and not that it is right.
/// </summary>
internal static class AccruedInterestLayer
{
    public static Layer Of(Package package, LoadedCore core) => throw new NotImplementedException();
}
