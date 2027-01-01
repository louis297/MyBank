using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Comparing;

/// <summary>
/// MG8 R23: the one reader of the legacy figures: a heading, and then a line for each account, with the members of their tables in their order. It is written from those
/// tables, and shares no code with the legacy side, which writes the file.
/// </summary>
internal sealed class LegacyFiguresReading(IAccountNumberRule accountNumbers)
{
    /// <summary>Reads the file whole. Throws <see cref="RunRefused"/> at the first thing that is not as the form says.</summary>
    public Task<LegacyFigures> Read(string file, CancellationToken cancellationToken) => throw new NotImplementedException($"{accountNumbers}");
}
