namespace MyBank.Contract.Tests;

/// <summary>CH1 R11: nothing under docs/contracts names a backend or a consumer.</summary>
public static class NameCheck
{
    private static readonly string[] Names = ["Fineract", "MyWealth"];

    public static IEnumerable<ContractFailure> Run(ContractSet set)
    {
        var folder = Path.Combine(set.Root, ContractPaths.Folder);
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var lines = File.ReadAllText(file).Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                foreach (var name in Names.Where(name => lines[index].Contains(name, StringComparison.OrdinalIgnoreCase)))
                {
                    yield return new ContractFailure(ContractSet.Relative(set.Root, file), $"line {index + 1}", $"the word {name}, which names a backend or a consumer");
                }
            }
        }
    }
}
