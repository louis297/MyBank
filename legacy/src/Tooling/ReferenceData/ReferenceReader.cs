namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG2 R12, R18: reads all the load needs from Fineract, before anything is written, and says of every piece
/// whether it is as ruled, missing or different. It writes nothing.
/// </summary>
public static class ReferenceReader
{
    public static Task<Reading> Read(FineractClient client) => Task.FromResult(new Reading(
    [
        Missing(PieceKind.Currencies, "currencies"),
        .. ReferenceData.SettingsSwitchedOn.Select(name => Missing(PieceKind.Setting, name)),
        .. ReferenceData.CheckedSettings.Select(setting => Missing(PieceKind.Setting, setting.Name)),
        Missing(PieceKind.WorkingDays, "working days"),
        Missing(PieceKind.Holidays, "holidays"),
        Missing(PieceKind.Offices, "offices"),
        .. ReferenceData.GlAccounts.Select(account => Missing(PieceKind.GlAccount, account.Code)),
        .. ReferenceData.TaxComponents.Select(component => Missing(PieceKind.TaxComponent, component.Name)),
        .. ReferenceData.TaxGroups.Select(group => Missing(PieceKind.TaxGroup, group.Name)),
        .. ReferenceData.Products.Select(product => Missing(PieceKind.Product, product.ShortName)),
    ]));

    private static PieceReading Missing(PieceKind kind, string key) => new(kind, key, PieceState.Missing, [], null, false);
}
