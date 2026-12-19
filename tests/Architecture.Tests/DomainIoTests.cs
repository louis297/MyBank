using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK4 R4: domain code names no type of the base class library that the table "I/O" lists.</summary>
public sealed class DomainIoTests
{
    private static readonly object[] IoUses =
    [
        new object[] { "public bool Exists(string path) => System.IO.File.Exists(path);", "System.IO.File" },
        new object[] { "public void Use(System.IO.Stream stream) { }", "System.IO.Stream" },
        new object[] { "public void Use(System.IO.Compression.GZipStream stream) { }", "System.IO.Compression.GZipStream" },
        new object[] { "public void Use(System.Net.Http.HttpClient client) { }", "System.Net.Http.HttpClient" },
        new object[] { "public object Address() => System.Net.IPAddress.Loopback;", "System.Net.IPAddress" },
        new object[] { "public void Use(System.Data.Common.DbConnection connection) { }", "System.Data.Common.DbConnection" },
        new object[] { "public void Say() => Console.WriteLine(\"hello\");", "System.Console" },
        new object[] { "public int Id() => System.Diagnostics.Process.GetCurrentProcess().Id;", "System.Diagnostics.Process" },
        new object[] { "public int Read() { try { return 1; } catch (System.IO.IOException) { return 0; } }", "System.IO.IOException" },
    ];

    [TestCaseSource(nameof(IoUses))]
    public void Domain_code_that_names_a_type_of_the_table_is_a_failure(string members, string thing)
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type("MyBank.Core.Ledger.Domain", members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Core.Ledger"), "MyBank.Core.Ledger.Domain.Case", thing, "ADR 0001 point 14"),
        }));
    }

    [TestCaseSource(nameof(IoUses))]
    public void Code_that_is_not_domain_code_may_name_a_type_of_the_table(string members, string thing)
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type("MyBank.Core.Ledger", members));

        Assert.That(code.Failures(), Is.Empty, thing);
    }

    [Test]
    public void Domain_code_may_name_other_types_of_the_base_class_library_and_write_an_iterator()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type("MyBank.Core.Ledger.Domain", """
            public string Text() => new System.Text.StringBuilder("a").Append('b').ToString();

            public Task Done() => Task.CompletedTask;

            public void Check(bool condition) => Debug.Assert(condition);

            public IEnumerable<int> Numbers()
            {
                yield return 1;
                yield return 2;
            }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }
}
