using static MyBank.Architecture.Tests.MemberRule;

namespace MyBank.Architecture.Tests;

/// <summary>
/// The table "Rounding" of SK4 R8, kept with the test (ADR 0004 point 39): the members that round a decimal, a
/// conversion of a decimal to an integer type among them. A change is made in the SK4 spec and here in the same
/// change (SK4 R10).
/// </summary>
public static class RoundingTable
{
    private const string Decimal = "System.Decimal";
    private const string BigInteger = "System.Numerics.BigInteger";

    private static readonly string[] Roundings = ["Round", "Floor", "Ceiling", "Truncate"];
    private static readonly string[] Creates = ["CreateChecked", "CreateSaturating", "CreateTruncating"];

    /// <summary>The integer types of SK4: sbyte to ulong, nint, nuint, char, Int128, UInt128 and BigInteger.</summary>
    public static IReadOnlyList<string> IntegerTypes { get; } =
    [
        "System.SByte", "System.Byte", "System.Int16", "System.UInt16", "System.Int32", "System.UInt32",
        "System.Int64", "System.UInt64", "System.IntPtr", "System.UIntPtr", "System.Char",
        "System.Int128", "System.UInt128", BigInteger,
    ];

    public static IReadOnlyList<MemberRule> Members { get; } =
    [
        .. Methods("System.Math", Roundings).Select(rule => rule.TakingAnyOf(Decimal)),
        .. Methods(Decimal, Roundings),

        ExplicitConversion(Decimal).WithParameters(Decimal).Returning([.. IntegerTypes]),
        .. Methods(Decimal, "ToByte", "ToSByte", "ToInt16", "ToUInt16", "ToInt32", "ToUInt32", "ToInt64", "ToUInt64", "ToOACurrency"),
        .. Methods("System.Convert", "ToByte", "ToSByte", "ToInt16", "ToUInt16", "ToInt32", "ToUInt32", "ToInt64", "ToUInt64", "ToChar")
            .Select(rule => rule.WithParameters(Decimal)),

        ExplicitConversion("System.Int128").WithParameters(Decimal),
        ExplicitConversion("System.UInt128").WithParameters(Decimal),
        ExplicitConversion(BigInteger).WithParameters(Decimal),
        Constructor(BigInteger).WithParameters(Decimal),

        .. IntegerTypes.SelectMany(type => Methods(type, Creates)).Select(rule => rule.WithTypeArgument(Decimal)),
    ];
}
