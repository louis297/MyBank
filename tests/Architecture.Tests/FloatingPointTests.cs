using static MyBank.Architecture.Tests.CaseCode;
using static MyBank.Architecture.Tests.CaseTree;

namespace MyBank.Architecture.Tests;

/// <summary>SK4 R7: outside Primitives, code converts no decimal to binary floating point, and none back.</summary>
public sealed class FloatingPointTests
{
    private const string Decimal = "System.Decimal";
    private const string Double = "System.Double";
    private const string Single = "System.Single";
    private const string Half = "System.Half";

    [TestCase("public double A(decimal amount) => (double)amount;", $"{Decimal}.op_Explicit({Decimal}): {Double}")]
    [TestCase("public float A(decimal amount) => (float)amount;", $"{Decimal}.op_Explicit({Decimal}): {Single}")]
    [TestCase("public decimal A(double rate) => (decimal)rate;", $"{Decimal}.op_Explicit({Double}): {Decimal}")]
    [TestCase("public decimal A(float ratio) => (decimal)ratio;", $"{Decimal}.op_Explicit({Single}): {Decimal}")]
    [TestCase("public double A(decimal amount) => decimal.ToDouble(amount);", $"{Decimal}.ToDouble({Decimal})")]
    [TestCase("public float A(decimal amount) => decimal.ToSingle(amount);", $"{Decimal}.ToSingle({Decimal})")]
    [TestCase("public decimal A(double rate) => new decimal(rate);", $"{Decimal}..ctor({Double})")]
    [TestCase("public decimal A(float ratio) => new decimal(ratio);", $"{Decimal}..ctor({Single})")]
    [TestCase("public Half A(decimal amount) => (Half)amount;", $"{Half}.op_Explicit({Decimal}): {Half}")]
    [TestCase("public decimal A(Half half) => (decimal)half;", $"{Half}.op_Explicit({Half}): {Decimal}")]
    [TestCase("public double A(decimal amount) => Convert.ToDouble(amount);", $"System.Convert.ToDouble({Decimal})")]
    [TestCase("public float A(decimal amount) => Convert.ToSingle(amount);", $"System.Convert.ToSingle({Decimal})")]
    [TestCase("public decimal A(double rate) => Convert.ToDecimal(rate);", $"System.Convert.ToDecimal({Double})")]
    [TestCase("public decimal A(float ratio) => Convert.ToDecimal(ratio);", $"System.Convert.ToDecimal({Single})")]
    [TestCase("public decimal A(double rate) => decimal.CreateChecked(rate);", $"{Decimal}.CreateChecked<{Double}>")]
    [TestCase("public decimal A(float ratio) => decimal.CreateSaturating(ratio);", $"{Decimal}.CreateSaturating<{Single}>")]
    [TestCase("public double A(decimal amount) => double.CreateTruncating(amount);", $"{Double}.CreateTruncating<{Decimal}>")]
    [TestCase("public float A(decimal amount) => float.CreateChecked(amount);", $"{Single}.CreateChecked<{Decimal}>")]
    public void A_member_of_the_table_is_a_failure(string members, string thing)
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", members));

        Assert.That(code.Failures(), Is.EquivalentTo(new[] { Conversion("Channels", "MyBank.Channels.Case", thing) }));
    }

    [TestCase("BankApi", "MyBank.BankApi")]
    [TestCase("SchemaApplicator", "MyBank.SchemaApplicator")]
    [TestCase("Platform", "MyBank.Platform")]
    [TestCase("Core.Ledger", "MyBank.Core.Ledger.Domain")]
    [TestCase("Core.Products", "MyBank.Core.Products.Domain")]
    [TestCase("Core.Interest", "MyBank.Core.Interest.Domain")]
    [TestCase("Core.Eod", "MyBank.Core.Eod.Domain")]
    public void Every_project_but_Primitives_is_checked(string project, string ns)
    {
        using var code = CodeCase.Clean().Add(project, Type(ns, "public double A(decimal amount) => (double)amount;"));

        Assert.That(code.Failures(), Is.EquivalentTo(new[]
        {
            Conversion(project, $"{ns}.Case", $"{Decimal}.op_Explicit({Decimal}): {Double}"),
        }));
    }

    [Test]
    public void Primitives_may_convert()
    {
        using var code = CodeCase.Clean().Add("Primitives", Type("MyBank.Primitives", "public double A(decimal amount) => (double)amount;"));

        Assert.That(code.Failures(), Is.Empty);
    }

    [Test]
    public void Integers_arithmetic_conversions_between_binary_types_and_constants_are_not_failures()
    {
        using var code = CodeCase.Clean().Add("Channels", Type("MyBank.Channels", """
            public decimal A(int count, decimal amount, double rate)
            {
                var fromCount = (decimal)count;
                var doubled = amount * 2;
                var third = amount / 3m;
                var countAsDouble = (double)count;
                var rateAsFloat = (float)rate;
                var converted = Convert.ToDouble(count) + Convert.ToDouble(rateAsFloat) + countAsDouble;
                var created = decimal.CreateChecked(count) + Convert.ToDecimal(count);
                var constant = (double)1.5m;
                return fromCount + doubled + third + created + (converted > constant ? 1 : 0);
            }
            """));

        Assert.That(code.Failures(), Is.Empty);
    }

    private static CodeFailure Conversion(string project, string type, string thing) =>
        new(Src(project), type, thing, "ADR 0004 point 10");
}
