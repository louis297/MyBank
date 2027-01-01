namespace MyBank.Migration.Forwarding;

/// <summary>MG8 R16: the verb <c>forward</c>, which gives the new core the business of a parallel run.</summary>
internal static class ForwardVerb
{
    private const string Name = "forward";

    public static Verb Verb { get; } = new(Name, $"{Name} <package> <plans>", WhatIsWrong, run => BankSide.Run(Name, run, (_, _) => throw new NotImplementedException()));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _] => null,
        [_, _, var third, ..] => $"One argument too many: {third}.",
        _ => $"The verb {Name} needs the folder of a package and the folder of the plans.",
    };
}
