using static MyBank.Architecture.Tests.MemberRule;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The table "Conversions" of SK4 R7, kept with the test (ADR 0004 point 39): the members that convert between
/// decimal and binary floating point. A change is made in the SK4 spec and here in the same change (SK4 R10).
/// </summary>
public static class ConversionTable
{
    private const string Decimal = "System.Decimal";
    private const string Double = "System.Double";
    private const string Single = "System.Single";
    private const string Half = "System.Half";
    private const string Convert = "System.Convert";

    private static readonly string[] Creates = ["CreateChecked", "CreateSaturating", "CreateTruncating"];

    /// <summary>Binary floating point: double, float and Half.</summary>
    public static IReadOnlyList<string> BinaryFloatingPoint { get; } = [Double, Single, Half];

    public static IReadOnlyList<MemberRule> Members { get; } =
    [
        ExplicitConversion(Decimal).WithParameters(Double),
        ExplicitConversion(Decimal).WithParameters(Single),
        ExplicitConversion(Decimal).Returning(Double, Single),
        Method(Decimal, "ToDouble"),
        Method(Decimal, "ToSingle"),
        Constructor(Decimal).WithParameters(Double),
        Constructor(Decimal).WithParameters(Single),

        ExplicitConversion(Half).WithParameters(Decimal),
        ExplicitConversion(Half).Returning(Decimal),

        Method(Convert, "ToDouble").WithParameters(Decimal),
        Method(Convert, "ToSingle").WithParameters(Decimal),
        Method(Convert, "ToDecimal").WithParameters(Double),
        Method(Convert, "ToDecimal").WithParameters(Single),

        .. Methods(Decimal, Creates).Select(rule => rule.WithTypeArgument([.. BinaryFloatingPoint])),
        .. BinaryFloatingPoint.SelectMany(type => Methods(type, Creates)).Select(rule => rule.WithTypeArgument(Decimal)),
    ];
}
