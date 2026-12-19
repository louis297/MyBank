namespace MyBank.Architecture.Tests;

/// <summary>Source text for the cases of the code checks.</summary>
public static class CaseCode
{
    /// <summary>
    /// The usings every case file starts with, so that a case names a type by its short name. They name only what
    /// every assembly of a case is compiled against.
    /// </summary>
    public const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Numerics;
        using System.Threading;
        using System.Threading.Tasks;
        using Some.Package;
        """;

    /// <summary>The usings of the clean set's projects, for a case in a project compiled after Core.Ledger.</summary>
    public const string ModuleUsings = """
        using MyBank.Core.Ledger;
        using MyBank.Core.Ledger.Domain;
        using MyBank.Platform;
        using MyBank.Primitives;
        """;

    /// <summary>
    /// A file that declares <c>public sealed class Case</c> in <paramref name="ns"/>, with <paramref name="members"/>
    /// as its body.
    /// </summary>
    public static string Type(string ns, string members) => File(ns, CaseClass(members));

    /// <summary>The same as <see cref="Type"/>, with the usings of the clean set's projects as well.</summary>
    public static string ModuleType(string ns, string members) => ModuleFile(ns, CaseClass(members));

    /// <summary>A file with any declarations in <paramref name="ns"/>.</summary>
    public static string File(string ns, string declarations) => $$"""
        {{Usings}}

        namespace {{ns}};

        {{declarations}}
        """;

    /// <summary>The same as <see cref="File"/>, with the usings of the clean set's projects as well.</summary>
    public static string ModuleFile(string ns, string declarations) => $$"""
        {{Usings}}
        {{ModuleUsings}}

        namespace {{ns}};

        {{declarations}}
        """;

    /// <summary>The line, counted from 1, of the first line of <paramref name="text"/> that holds <paramref name="fragment"/>.</summary>
    public static int LineOf(string text, string fragment) =>
        text.Split('\n').Select((line, index) => (line, index)).First(pair => pair.line.Contains(fragment, StringComparison.Ordinal)).index + 1;

    private static string CaseClass(string members) => $$"""
        public sealed class Case
        {
            {{members}}
        }
        """;
}
