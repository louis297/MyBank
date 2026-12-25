using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>
/// SK4 R8: outside Primitives, code rounds no decimal, and converts none to an integer type. With the failures of
/// SK4 R11 that need two rules.
/// </summary>
public sealed class RoundingTests
{
    private const string Decimal = "System.Decimal";
    private const string Math = "System.Math";

    [TestCase("public decimal A(decimal amount) => Math.Round(amount);", $"{Math}.Round({Decimal})")]
    [TestCase("public decimal A(decimal amount) => Math.Round(amount, 2);", $"{Math}.Round({Decimal}, System.Int32)")]
    [TestCase("public decimal A(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero);",
        $"{Math}.Round({Decimal}, System.MidpointRounding)")]
    [TestCase("public decimal A(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);",
        $"{Math}.Round({Decimal}, System.Int32, System.MidpointRounding)")]
    [TestCase("public decimal A(decimal amount) => Math.Floor(amount);", $"{Math}.Floor({Decimal})")]
    [TestCase("public decimal A(decimal amount) => Math.Ceiling(amount);", $"{Math}.Ceiling({Decimal})")]
    [TestCase("public decimal A(decimal amount) => Math.Truncate(amount);", $"{Math}.Truncate({Decimal})")]
    [TestCase("public decimal A(decimal amount) => decimal.Round(amount, 2);", $"{Decimal}.Round({Decimal}, System.Int32)")]
    [TestCase("public decimal A(decimal amount) => decimal.Floor(amount);", $"{Decimal}.Floor({Decimal})")]
    [TestCase("public decimal A(decimal amount) => decimal.Ceiling(amount);", $"{Decimal}.Ceiling({Decimal})")]
    [TestCase("public decimal A(decimal amount) => decimal.Truncate(amount);", $"{Decimal}.Truncate({Decimal})")]
    [TestCase("public long A(decimal amount) => (long)amount;", $"{Decimal}.op_Explicit({Decimal}): System.Int64")]
    [TestCase("public int A(decimal amount) => (int)amount;", $"{Decimal}.op_Explicit({Decimal}): System.Int32")]
    [TestCase("public long A(decimal amount) => (long)(amount * 100);", $"{Decimal}.op_Explicit({Decimal}): System.Int64")]
    [TestCase("public int A(decimal amount) => decimal.ToInt32(amount);", $"{Decimal}.ToInt32({Decimal})")]
    [TestCase("public long A(decimal amount) => decimal.ToInt64(amount);", $"{Decimal}.ToInt64({Decimal})")]
    [TestCase("public int A(decimal amount) => Convert.ToInt32(amount);", $"System.Convert.ToInt32({Decimal})")]
    [TestCase("public long A(decimal amount) => Convert.ToInt64(amount);", $"System.Convert.ToInt64({Decimal})")]
    [TestCase("public Int128 A(decimal amount) => (Int128)amount;", $"System.Int128.op_Explicit({Decimal}): System.Int128")]
    [TestCase("public BigInteger A(decimal amount) => (BigInteger)amount;",
        $"System.Numerics.BigInteger.op_Explicit({Decimal}): System.Numerics.BigInteger")]
    [TestCase("public BigInteger A(decimal amount) => new BigInteger(amount);", $"System.Numerics.BigInteger..ctor({Decimal})")]
    [TestCase("public long A(decimal amount) => long.CreateTruncating(amount);", $"System.Int64.CreateTruncating<{Decimal}>")]
    [TestCase("public int A(decimal amount) => int.CreateChecked(amount);", $"System.Int32.CreateChecked<{Decimal}>")]
    public void A_member_of_the_table_is_a_failure(string members, string thing)
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Rounding("Channels", "MyBank.Channels.Case", thing) }));
    }

    [TestCase("BankApi", "MyBank.BankApi")]
    [TestCase("Platform", "MyBank.Platform")]
    [TestCase("Core.Ledger", "MyBank.Core.Ledger.Domain")]
    [TestCase("Core.Products", "MyBank.Core.Products")]
    [TestCase("Core.Interest", "MyBank.Core.Interest")]
    [TestCase("Core.Eod", "MyBank.Core.Eod")]
    public void Every_project_but_Primitives_is_checked(string project, string ns)
    {
        using var code = CodeCase.Clean().Add(project, Type(ns, "public decimal A(decimal amount) => Math.Round(amount, 2);"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Rounding(project, $"{ns}.Case", $"{Math}.Round({Decimal}, System.Int32)"),
        }));
    }

    [Test]
    public void Primitives_may_round()
    {
        using var code = CodeCase.Clean().Add("Primitives", Type(
            "MyBank.Primitives", "public decimal A(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void What_does_not_round_a_decimal_is_not_a_failure()
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", """
            public decimal A(double rate, decimal amount, decimal other, long units)
            {
                var rounded = Math.Round(rate) + Math.Floor(rate);
                var kept = Math.Abs(amount) + Math.Max(amount, other) + Math.Sign(amount);
                var compared = decimal.Compare(amount, other) + amount.CompareTo(other);
                return kept + compared + (decimal)units + (rounded > 0 ? 1 : 0);
            }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void A_case_that_breaks_two_rules_in_two_projects_reports_both()
    {
        using var code = CodeCase.Clean()
            .Add("Core.Ledger", Type("MyBank.Core.Ledger", "public DateTime A() => DateTime.UtcNow;"))
            .Add("Channels", Type("MyBank.Channels", "public decimal A(decimal amount) => Math.Round(amount, 2);"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Core.Ledger"), "MyBank.Core.Ledger.Case", "System.DateTime.UtcNow", "ADR 0003 point 7"),
            Rounding("Channels", "MyBank.Channels.Case", $"{Math}.Round({Decimal}, System.Int32)"),
        }));
    }

    [Test]
    public void A_clock_read_and_a_rounding_on_one_line_are_two_failures()
    {
        var source = Type("MyBank.Core.Ledger", "public decimal A(decimal amount) => Math.Round(amount + DateTime.UtcNow.Day, 2);");
        using var code = CodeCase.Clean().Add("Core.Ledger", source);
        var line = LineOf(source, "Math.Round");

        Assert.That(code.FailuresWithPlaces(), Is.EquivalentTo(new[]
        {
            new CodeFailure(Src("Core.Ledger"), "MyBank.Core.Ledger.Case", "System.DateTime.UtcNow", "ADR 0003 point 7",
                "src/Core.Ledger/Case.cs", line),
            Rounding("Core.Ledger", "MyBank.Core.Ledger.Case", $"{Math}.Round({Decimal}, System.Int32)") with
            {
                Source = "src/Core.Ledger/Case.cs",
                Line = line,
            },
        }));
    }

    private static CodeFailure Rounding(string project, string type, string thing) =>
        new(Src(project), type, thing, "ADR 0004 point 25");
}
