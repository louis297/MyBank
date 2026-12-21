using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyBank.Primitives;

namespace MyBank.Platform;

/// <summary>
/// How four types become columns, written once (ADR 0004 points 12, 13 and 15, ADR 0003 points 8 and 14, CH2 R7).
/// Each such column is marked in the model with <see cref="Annotation"/>, so that the model test can find it.
/// </summary>
public static class Columns
{
    /// <summary>The annotation that marks a column of this mapping, with one of the four kinds below.</summary>
    public const string Annotation = "MyBank:Column";

    /// <summary>The annotation of an amount that names the property of its currency.</summary>
    public const string CurrencyOfAmount = "MyBank:CurrencyOfAmount";

    public const string CurrencyKind = "currency";
    public const string AmountKind = "amount";
    public const string BusinessDateKind = "businessDate";
    public const string InstantKind = "instant";

    /// <summary>The collation of a currency column.</summary>
    public const string BinaryCollation = "Latin1_General_100_BIN2";

    /// <summary>A currency as a <c>char(3)</c> column in the binary collation. A code the table lacks fails when read.</summary>
    public static PropertyBuilder<Currency> AsCurrency(this PropertyBuilder<Currency> property) => throw new NotImplementedException();

    /// <summary>
    /// An amount as a <c>decimal(19,4)</c> column. The entity holds it in the field <paramref name="field"/>, written
    /// from a <see cref="Money"/>, and the column is read back with the currency of the property
    /// <paramref name="currencyProperty"/> of its row: an amount its currency cannot hold fails when read. The property
    /// named like the column, which gives the money, is not mapped.
    /// </summary>
    public static PropertyBuilder<decimal> Amount<TEntity>(this EntityTypeBuilder<TEntity> entity, string column, string field, string currencyProperty)
        where TEntity : class => throw new NotImplementedException();

    /// <summary>A business date as a <c>date</c> column.</summary>
    public static PropertyBuilder<BusinessDate> AsBusinessDate(this PropertyBuilder<BusinessDate> property) => throw new NotImplementedException();

    /// <summary>An instant as a <c>datetimeoffset</c> column. Writing one whose offset is not zero fails.</summary>
    public static PropertyBuilder<DateTimeOffset> AsInstant(this PropertyBuilder<DateTimeOffset> property) => throw new NotImplementedException();

    /// <summary>The amount of money for a field that <see cref="Amount{TEntity}"/> maps, held in the currency given.</summary>
    public static decimal AmountOf(Money money, Currency currency) => throw new NotImplementedException();
}
