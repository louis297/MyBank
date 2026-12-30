using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R5, MG4 R3: in the projects above the hosts, and in the extract part of the migration tool, code reads no clock of the operating system and does not use the
/// machine's time zone. With R1 (the check reads what the compiler bound) and R11 (where a failure was found).
/// </summary>
public sealed class ClockTests
{
    private const string Ledger = "MyBank.Core.Ledger";
    private const string Task = "System.Threading.Tasks.Task";

    private static readonly object[] Refused =
    [
        Case("public DateTime A() => DateTime.Now;", "System.DateTime.Now"),
        Case("public DateTime A() => DateTime.UtcNow;", "System.DateTime.UtcNow"),
        Case("public DateTime A() => DateTime.Today;", "System.DateTime.Today"),
        Case("public DateTimeOffset A() => DateTimeOffset.Now;", "System.DateTimeOffset.Now"),
        Case("public DateTimeOffset A() => DateTimeOffset.UtcNow;", "System.DateTimeOffset.UtcNow"),
        Case("public TimeProvider A() => TimeProvider.System;", "System.TimeProvider.System"),
        Case("public int A() => Environment.TickCount;", "System.Environment.TickCount"),
        Case("public long A() => Environment.TickCount64;", "System.Environment.TickCount64"),

        Case("public void A() => Stopwatch.StartNew();", "System.Diagnostics.Stopwatch.StartNew()"),
        Case("public long A() => Stopwatch.GetTimestamp();", "System.Diagnostics.Stopwatch.GetTimestamp()"),
        Case("public Stopwatch? Watch;", "System.Diagnostics.Stopwatch"),
        Case("public Type A() => typeof(Stopwatch);", "System.Diagnostics.Stopwatch"),

        Case("public TimeZoneInfo A() => TimeZoneInfo.Local;", "System.TimeZoneInfo.Local"),
        Case("public DateTime A(DateTime d) => TimeZoneInfo.ConvertTimeToUtc(d);",
            "System.TimeZoneInfo.ConvertTimeToUtc(System.DateTime)"),
        Case("public DateTime A(DateTime d, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(d, zone);",
            "System.TimeZoneInfo.ConvertTime(System.DateTime, System.TimeZoneInfo)"),
        Case("#pragma warning disable CS0618\npublic object A() => TimeZone.CurrentTimeZone;", "System.TimeZone.CurrentTimeZone"),

        Case("public DateTime A(DateTime d) => d.ToLocalTime();", "System.DateTime.ToLocalTime()"),
        Case("public DateTime A(DateTime d) => d.ToUniversalTime();", "System.DateTime.ToUniversalTime()"),
        Case("public DateTimeOffset A(DateTimeOffset d) => d.ToLocalTime();", "System.DateTimeOffset.ToLocalTime()"),
        Case("public DateTime A(DateTimeOffset d) => d.LocalDateTime;", "System.DateTimeOffset.LocalDateTime"),
        Case("public DateTimeOffset A(DateTime d) => new DateTimeOffset(d);", "System.DateTimeOffset..ctor(System.DateTime)"),
        Case("public DateTimeOffset A(DateTime d) => d;",
            "System.DateTimeOffset.op_Implicit(System.DateTime): System.DateTimeOffset"),

        Case("public DateTimeOffset A(TimeProvider p) => p.GetLocalNow();", "System.TimeProvider.GetLocalNow()"),
        Case("public TimeZoneInfo A(TimeProvider p) => p.LocalTimeZone;", "System.TimeProvider.LocalTimeZone"),

        Case("public Task A() => Task.Delay(100);", $"{Task}.Delay(System.Int32)"),
        Case("public Task A(CancellationToken token) => Task.Delay(100, token);",
            $"{Task}.Delay(System.Int32, System.Threading.CancellationToken)"),
        Case("public Task A(TimeSpan span) => Task.Delay(span);", $"{Task}.Delay(System.TimeSpan)"),
        Case("public Task A(TimeSpan span, CancellationToken token) => Task.Delay(span, token);",
            $"{Task}.Delay(System.TimeSpan, System.Threading.CancellationToken)"),
        Case("public Task A(Task task, TimeSpan span) => task.WaitAsync(span);", $"{Task}.WaitAsync(System.TimeSpan)"),
        Case("public Task A(Task task, TimeSpan span, CancellationToken token) => task.WaitAsync(span, token);",
            $"{Task}.WaitAsync(System.TimeSpan, System.Threading.CancellationToken)"),
        Case("public Task<int> A(Task<int> task, TimeSpan span) => task.WaitAsync(span);",
            $"{Task}`1<System.Int32>.WaitAsync(System.TimeSpan)"),
        Case("public Task<int> A(Task<int> task, TimeSpan span, CancellationToken token) => task.WaitAsync(span, token);",
            $"{Task}`1<System.Int32>.WaitAsync(System.TimeSpan, System.Threading.CancellationToken)"),
        Case("public bool A(Task task) => task.Wait(100);", $"{Task}.Wait(System.Int32)"),
        Case("public bool A(Task task, TimeSpan span) => task.Wait(span);", $"{Task}.Wait(System.TimeSpan)"),
        Case("public bool A(Task[] tasks) => Task.WaitAll(tasks, 100);", $"{Task}.WaitAll({Task}[], System.Int32)"),
        Case("public int A(Task[] tasks, TimeSpan span) => Task.WaitAny(tasks, span);", $"{Task}.WaitAny({Task}[], System.TimeSpan)"),

        Case("public void A() => Thread.Sleep(100);", "System.Threading.Thread.Sleep(System.Int32)"),
        Case("public void A(TimeSpan span) => Thread.Sleep(span);", "System.Threading.Thread.Sleep(System.TimeSpan)"),

        Case("public object A() => new CancellationTokenSource(100);", "System.Threading.CancellationTokenSource..ctor(System.Int32)"),
        Case("public object A(TimeSpan span) => new CancellationTokenSource(span);",
            "System.Threading.CancellationTokenSource..ctor(System.TimeSpan)"),
        Case("public void A(CancellationTokenSource source) => source.CancelAfter(100);",
            "System.Threading.CancellationTokenSource.CancelAfter(System.Int32)"),
        Case("public void A(CancellationTokenSource source, TimeSpan span) => source.CancelAfter(span);",
            "System.Threading.CancellationTokenSource.CancelAfter(System.TimeSpan)"),

        Case("public object A(TimeSpan span) => new PeriodicTimer(span);", "System.Threading.PeriodicTimer..ctor(System.TimeSpan)"),
        Case("public object A(TimerCallback callback) => new System.Threading.Timer(callback);",
            "System.Threading.Timer..ctor(System.Threading.TimerCallback)"),
        Case("public System.Timers.Timer? Timer;", "System.Timers.Timer"),
    ];

    private static readonly string[] AboveTheHosts =
    [
        "Primitives", "Platform", "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod", "Backends.Port",
        "Backends.Fineract", "Backends.NewCore", "Payments", "Channels",
    ];

    private static readonly string[] NotChecked =
        ["BankApi", "BankWorker", "Migration", "ServiceDefaults", "AppHost", "SchemaApplicator"];

    [TestCaseSource(nameof(Refused))]
    public void A_member_or_type_of_the_table_is_a_failure(string members, string thing)
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(Ledger, members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Case", thing) }));
    }

    [TestCase("public sealed class Fake : TimeProvider { }")]
    [TestCase("file sealed class Fake : TimeProvider { }")]
    [TestCase("public sealed class Fake : TimeProvider { public override DateTimeOffset GetUtcNow() => default; }")]
    public void A_type_that_derives_from_TimeProvider_is_a_failure(string declarations)
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", File(Ledger, declarations));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Fake", "System.TimeProvider") }));
    }

    [Test]
    public void A_type_of_the_table_in_an_attribute_of_the_assembly_is_a_failure_of_the_assembly()
    {
        using var code = CodeCase.Clean().Add(
            "Core.Ledger", $"{Usings}\n\n[assembly: DebuggerDisplay(\"clock\", Target = typeof(Stopwatch))]\n");

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", "the assembly", "System.Diagnostics.Stopwatch") }));
    }

    [TestCase("public Func<DateTime> A() => () => DateTime.UtcNow;")]
    [TestCase("public async Task<DateTime> A() { await Task.Yield(); return DateTime.UtcNow; }")]
    [TestCase("public IEnumerable<DateTime> A() { yield return DateTime.UtcNow; }")]
    public void A_read_the_compiler_moved_into_a_type_of_its_own_is_a_failure_of_the_type_the_source_wrote(string members)
    {
        var source = Type(Ledger, members);
        using var code = CodeCase.Clean().Add("Core.Ledger", source);

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[]
        {
            Clock("Core.Ledger", $"{Ledger}.Case", "System.DateTime.UtcNow") with
            {
                Source = "src/Core.Ledger/Case.cs",
                Line = LineOf(source, "DateTime.UtcNow"),
            },
        }));
    }

    [Test]
    public void A_read_inside_an_expression_tree_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(
            Ledger, "public Expression<Func<DateTime, bool>> A() => at => at < DateTime.UtcNow;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Case", "System.DateTime.UtcNow") }));
    }

    [Test]
    public void A_method_group_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(
            Ledger, "public Func<int, Task> A() { Func<int, Task> wait = Task.Delay; return wait; }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Case", $"{Task}.Delay(System.Int32)") }));
    }

    [TestCaseSource(nameof(AboveTheHosts))]
    public void A_read_in_each_project_above_the_hosts_is_a_failure(string project)
    {
        using var code = CodeCase.Clean().Add(project, Type($"MyBank.{project}", "public DateTime A() => DateTime.UtcNow;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock(project, $"MyBank.{project}.Case", "System.DateTime.UtcNow") }));
    }

    [Test]
    public void The_extract_part_of_the_migration_tool_reads_no_clock_and_makes_no_TimeProvider()
    {
        const string Extract = "MyBank.Migration.Extract";
        using var code = CodeCase.Clean()
            .Add("Migration.Extract", Type(Extract, "public DateTime A() => DateTime.UtcNow;"))
            .Add("Migration.Extract", "src/Migration.Extract/Fake.cs", File(Extract, "public sealed class Fake : TimeProvider { }"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Clock("Migration.Extract", $"{Extract}.Case", "System.DateTime.UtcNow"),
            Clock("Migration.Extract", $"{Extract}.Fake", "System.TimeProvider"),
        }));
    }

    [Test]
    public void A_read_in_domain_code_is_a_failure()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type($"{Ledger}.Domain", "public DateTime A() => DateTime.UtcNow;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Domain.Case", "System.DateTime.UtcNow") }));
    }

    [TestCaseSource(nameof(NotChecked))]
    public void The_hosts_and_the_tools_are_not_checked(string project)
    {
        using var code = CodeCase.Clean().Add(project, Type($"MyBank.{project}", """
            public DateTime A() => DateTime.UtcNow;
            public TimeProvider B() => TimeProvider.System;
            public Task C() => Task.Delay(100);
            public sealed class Fake : TimeProvider { }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void Waits_and_sources_that_take_no_time_are_not_failures()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(Ledger, """
            public Task A(Task task, CancellationToken token, Task[] tasks)
            {
                task.Wait();
                task.Wait(token);
                Task.WaitAll(tasks);
                return task.WaitAsync(token);
            }

            public void B()
            {
                using var source = new CancellationTokenSource();
                source.Cancel();
            }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_time_zone_found_by_its_id_and_a_value_with_an_offset_are_not_failures()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(Ledger, """
            public DateTimeOffset A(DateTime dateTime, DateTimeOffset dateTimeOffset)
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");
                var converted = TimeZoneInfo.ConvertTime(dateTimeOffset, zone);
                var offset = zone.GetUtcOffset(dateTimeOffset);
                var made = new DateTimeOffset(dateTime, offset);
                return converted < made ? dateTimeOffset.ToUniversalTime() : made;
            }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_using_static_hides_nothing_from_the_check()
    {
        var source = "using static System.DateTime;\n" + Type(Ledger, "public DateTime A() => UtcNow;");
        using var code = CodeCase.Clean().Add("Core.Ledger", source);

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Case", "System.DateTime.UtcNow") }));
    }

    [Test]
    public void A_nameof_and_a_comment_are_not_uses()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(
            Ledger, "public string A() => nameof(DateTime.UtcNow); // DateTime.UtcNow"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_failure_names_the_source_file_and_the_line()
    {
        const string source = """
            using System;

            namespace MyBank.Core.Ledger.Postings;

            public sealed class PostingWriter
            {
                public string Name => "writer";

                public int Count { get; set; }

                public DateTime At() =>
                    DateTime.UtcNow;
            }
            """;
        using var code = CodeCase.Clean().Add("Core.Ledger", "src/Core.Ledger/Postings/PostingWriter.cs", source);

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[]
        {
            Clock("Core.Ledger", $"{Ledger}.Postings.PostingWriter", "System.DateTime.UtcNow") with
            {
                Source = "src/Core.Ledger/Postings/PostingWriter.cs",
                Line = 12,
            },
        }));
    }

    [Test]
    public void Two_reads_on_one_line_are_one_failure()
    {
        var source = Type(Ledger, "public TimeSpan A() => DateTime.UtcNow - DateTime.UtcNow;");
        using var code = CodeCase.Clean().Add("Core.Ledger", source);

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[] { ClockAt(source, "DateTime.UtcNow - ") }));
    }

    [Test]
    public void Two_reads_on_two_lines_are_two_failures()
    {
        var source = Type(Ledger, """
            public TimeSpan A()
            {
                var first = DateTime.UtcNow;
                var second = DateTime.UtcNow;
                return second - first;
            }
            """);
        using var code = CodeCase.Clean().Add("Core.Ledger", source);

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[]
        {
            ClockAt(source, "var first"),
            ClockAt(source, "var second"),
        }));
    }

    [Test]
    public void With_no_symbols_a_failure_names_no_file_and_no_line()
    {
        using var code = CodeCase.Clean().Add("Core.Ledger", Type(Ledger, "public DateTime A() => DateTime.UtcNow;")).WithoutSymbols();

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[] { Clock("Core.Ledger", $"{Ledger}.Case", "System.DateTime.UtcNow") }));
    }

    private static object[] Case(string members, string thing) => [members, thing];

    private static CodeFailure Clock(string project, string type, string thing) =>
        new(Src(project), type, thing, "ADR 0003 point 7");

    private static CodeFailure ClockAt(string source, string fragment) =>
        Clock("Core.Ledger", $"{Ledger}.Case", "System.DateTime.UtcNow") with
        {
            Source = "src/Core.Ledger/Case.cs",
            Line = LineOf(source, fragment),
        };
}
