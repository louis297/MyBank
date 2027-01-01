namespace MyBank.Migration.Comparing;

/// <summary>MG8 R23: the verb <c>compare</c>, which sets what the new core did in a parallel run against what the legacy bank did.</summary>
internal static class CompareVerb
{
    private const string Name = "compare";

    public static Verb Verb { get; } = new(
        Name,
        $"{Name} <package> <plans> <legacy figures> <file>",
        WhatIsWrong,
        run => BankSide.Run(Name, NamedGlAccounts.None, run, (_, _) => throw new NotImplementedException()));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _, _, _] => null,
        [_, _, _, _, var fifth, ..] => $"One argument too many: {fifth}.",
        _ => $"The verb {Name} needs the folder of a package, the folder of the plans, the file of the legacy figures and a file.",
    };
}
