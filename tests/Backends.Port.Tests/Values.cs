using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Port.Tests;

/// <summary>Values the tests of the port's types build from.</summary>
internal static class Values
{
    public static readonly Currency Nzd = Currency.FromCode("NZD");

    public static readonly BusinessDate Date = BusinessDate.Of(2026, 12, 5);

    public static SourceReference Source(string id) => SourceReference.Of("fineract", id);

    public static Movement Credit(string id, decimal amount = 1.00m) =>
        Movement.Of(Source(id), Direction.Credit, Money.Of(amount, Nzd), Date, Date, MovementKind.Ordinary);
}
