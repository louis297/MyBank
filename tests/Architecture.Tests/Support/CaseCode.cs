namespace MyBank.Architecture.Tests;

/// <summary>Source text for the cases of the code checks.</summary>
public static class CaseCode
{
    /// <summary>The usings every case file starts with, so that a case names a type by its short name.</summary>
    public const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Numerics;
        using System.Threading;
        using System.Threading.Tasks;
        using MyBank.Core.Ledger;
        using MyBank.Core.Ledger.Domain;
        using MyBank.Platform;
        using MyBank.Primitives;
        using Some.Package;
        """;

    /// <summary>
    /// A file that declares <c>public sealed class Case</c> in <paramref name="ns"/>, with <paramref name="members"/>
    /// as its body.
    /// </summary>
    public static string Type(string ns, string members) => $$"""
        {{Usings}}

        namespace {{ns}};

        public sealed class Case
        {
            {{members}}
        }
        """;

    /// <summary>A file with any declarations in <paramref name="ns"/>.</summary>
    public static string File(string ns, string declarations) => $$"""
        {{Usings}}

        namespace {{ns}};

        {{declarations}}
        """;
}
