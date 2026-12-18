using System.Text;

namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>Script sets that tests write in code.</summary>
public static class Scripts
{
    public static Script Of(string fileName, string text) => new(fileName, Encoding.UTF8.GetBytes(text));

    public static ScriptSet Set(params Script[] scripts) => new(scripts);

    /// <summary>The small set (SK2, Test list): three scripts, each creating one table.</summary>
    public static IReadOnlyList<Script> Small { get; } =
    [
        Of("0001_first.sql", "-- owner: database\nCREATE TABLE dbo.SmallFirst (Id int NOT NULL);\n"),
        Of("0002_second.sql", "-- owner: database\nCREATE TABLE dbo.SmallSecond (Id int NOT NULL);\n"),
        Of("0003_third.sql", "-- owner: database\nCREATE TABLE dbo.SmallThird (Id int NOT NULL);\n"),
    ];

    /// <summary>A fourth script for the small set.</summary>
    public static Script SmallFourth { get; } =
        Of("0004_fourth.sql", "-- owner: database\nCREATE TABLE dbo.SmallFourth (Id int NOT NULL);\n");

    public static ScriptSet SmallSet(params Script[] more) => new([.. Small, .. more]);

    /// <summary>
    /// The full set (SK2, Test list): the real first script and four scripts, one for each project that owns
    /// tables, that break no rule of R32 to R38 and use everything those rules allow.
    /// </summary>
    public static IReadOnlyList<Script> Full =>
    [
        ScriptSet.Carried[0],
        .. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Cases", "FullSet"), "*.sql")
            .Order(StringComparer.Ordinal)
            .Select(path => new Script(Path.GetFileName(path), File.ReadAllBytes(path))),
    ];

    public static ScriptSet FullSet() => new(Full);
}
