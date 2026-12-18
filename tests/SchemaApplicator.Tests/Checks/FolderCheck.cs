namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// SK2 R32, the folder: it holds only schema scripts (R2), with no subfolder, and they are in order (R3).
/// </summary>
public static class FolderCheck
{
    public static IEnumerable<ScriptFailure> Run(string folder)
    {
        var failures = new List<ScriptFailure>();

        foreach (var subfolder in Directory.GetDirectories(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal))
        {
            failures.Add(new ScriptFailure($"{subfolder}/", 0, "a subfolder", Points.Adr0002(14)));
        }

        var names = Directory.GetFiles(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).ToList();
        foreach (var name in names.Where(name => !Script.HasValidName(name)))
        {
            failures.Add(new ScriptFailure(name, 0, "a file whose name is not of the form NNNN_short_title.sql", Points.Adr0002(14)));
        }

        var numbered = names.Where(Script.HasValidName).Select(name => (Name: name, Number: int.Parse(name[..4], System.Globalization.CultureInfo.InvariantCulture))).ToList();
        foreach (var repeat in numbered.GroupBy(script => script.Number).Where(group => group.Count() > 1))
        {
            failures.AddRange(repeat.Select(script =>
                new ScriptFailure(script.Name, 0, $"one of two or more scripts numbered {repeat.Key}", Points.Adr0002(14))));
        }

        var highest = numbered.Count == 0 ? 0 : numbered.Max(script => script.Number);
        for (var number = 1; number <= highest; number++)
        {
            if (numbered.All(script => script.Number != number))
            {
                failures.Add(new ScriptFailure(".", 0, $"no script is numbered {number}", Points.Adr0002(14)));
            }
        }

        foreach (var zero in numbered.Where(script => script.Number == 0))
        {
            failures.Add(new ScriptFailure(zero.Name, 0, "a script numbered 0; numbers start at 1", Points.Adr0002(14)));
        }

        return failures;
    }
}
