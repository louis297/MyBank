namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>records</c> (MG5 R30): every customer and every account of the package against the core, and those of the batch in the core against the package. It
/// shows that each record went where the package says, and says nothing of whether the package is true. A name, a tax number and a stated reason are never said.
/// </summary>
internal static class RecordsLayer
{
    public static Layer Of(Package package, LoadedCore core) => throw new NotImplementedException();
}
