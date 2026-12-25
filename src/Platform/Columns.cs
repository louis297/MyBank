using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MyBank.Primitives;

namespace MyBank.Platform;

/// <summary>
/// How five types become columns, written once (ADR 0004 points 12, 13, 15 and 19, ADR 0003 points 8 and 14, CH2 R7, PE2 R4).
/// Each such column is marked in the model with <see cref="Annotation"/>, so that the model test can find it.
/// </summary>
public static class Columns
{
    /// <summary>The annotation that marks a column of this mapping, with one of the five kinds below.</summary>
    public const string Annotation = "MyBank:Column";

    /// <summary>The annotation of an amount that names the property of its currency.</summary>
    public const string CurrencyOfAmount = "MyBank:CurrencyOfAmount";

    public const string CurrencyKind = "currency";
    public const string AmountKind = "amount";
    public const string UnroundedAmountKind = "unroundedAmount";
    public const string BusinessDateKind = "businessDate";
    public const string InstantKind = "instant";

    /// <summary>The collation of a currency column.</summary>
    public const string BinaryCollation = "Latin1_General_100_BIN2";

    private static readonly ValueConverter<Currency, string> CurrencyConverter =
        new(currency => currency.Code, code => Currency.FromCode(code));

    private static readonly ValueConverter<BusinessDate, DateOnly> BusinessDateConverter =
        new(date => date.ToDateOnly(), date => BusinessDate.FromDateOnly(date));

    private static readonly ValueConverter<DateTimeOffset, DateTimeOffset> InstantConverter =
        new(instant => WithZeroOffset(instant), instant => instant);

    /// <summary>
    /// A currency as a <c>char(3)</c> column in the binary collation. A code the table lacks fails when read. The column may
    /// be null when the property may: <c>Property(row => row.Currency!)</c>.
    /// </summary>
    public static PropertyBuilder<Currency> AsCurrency(this PropertyBuilder<Currency> property) =>
        property
            .HasConversion(CurrencyConverter)
            .HasColumnType("char(3)")
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false)
            .UseCollation(BinaryCollation)
            .HasAnnotation(Annotation, CurrencyKind);

    /// <summary>
    /// An amount as a <c>decimal(19,4)</c> column. The entity holds it in the field <paramref name="field"/>, written
    /// from a <see cref="Money"/>, and the column is read back with the currency of the property
    /// <paramref name="currencyProperty"/> of its row: an amount its currency cannot hold fails when read. The property
    /// named like the column, which gives the money, is not mapped.
    /// </summary>
    public static PropertyBuilder<decimal> Amount<TEntity>(this EntityTypeBuilder<TEntity> entity, string column, string field, string currencyProperty)
        where TEntity : class => AmountColumn<TEntity, decimal>(entity, column, field, currencyProperty, AmountKind, 19, 4);

    /// <summary>
    /// An amount that may be absent, as a <c>decimal(19,4)</c> column that may be null. The rest is as
    /// <see cref="Amount{TEntity}"/> has it: its currency is absent exactly when it is, which the table's check keeps.
    /// </summary>
    public static PropertyBuilder<decimal?> OptionalAmount<TEntity>(this EntityTypeBuilder<TEntity> entity, string column, string field, string currencyProperty)
        where TEntity : class => AmountColumn<TEntity, decimal?>(entity, column, field, currencyProperty, AmountKind, 19, 4);

    /// <summary>
    /// An unrounded amount as a <c>decimal(23,8)</c> column (PE2 R4). The rest is as <see cref="Amount{TEntity}"/> has it: the entity holds it in the
    /// field, written from an <see cref="UnroundedAmount"/>, and reads it back with the currency of its row. The column holds every unrounded amount,
    /// and nothing that is none.
    /// </summary>
    public static PropertyBuilder<decimal> Unrounded<TEntity>(this EntityTypeBuilder<TEntity> entity, string column, string field, string currencyProperty)
        where TEntity : class => AmountColumn<TEntity, decimal>(entity, column, field, currencyProperty, UnroundedAmountKind, 23, UnroundedAmount.DecimalPlaces);

    /// <summary>A business date as a <c>date</c> column.</summary>
    public static PropertyBuilder<BusinessDate> AsBusinessDate(this PropertyBuilder<BusinessDate> property) =>
        property
            .HasConversion(BusinessDateConverter)
            .HasColumnType("date")
            .HasAnnotation(Annotation, BusinessDateKind);

    /// <summary>A business date that may be absent, as a <c>date</c> column that may be null.</summary>
    public static PropertyBuilder<BusinessDate?> AsBusinessDate(this PropertyBuilder<BusinessDate?> property) =>
        property
            .HasConversion(BusinessDateConverter)
            .HasColumnType("date")
            .HasAnnotation(Annotation, BusinessDateKind);

    /// <summary>An instant as a <c>datetimeoffset</c> column. Writing one whose offset is not zero fails.</summary>
    public static PropertyBuilder<DateTimeOffset> AsInstant(this PropertyBuilder<DateTimeOffset> property) =>
        property
            .HasConversion(InstantConverter)
            .HasColumnType("datetimeoffset")
            .HasAnnotation(Annotation, InstantKind);

    /// <summary>An instant that may be absent, as a <c>datetimeoffset</c> column that may be null.</summary>
    public static PropertyBuilder<DateTimeOffset?> AsInstant(this PropertyBuilder<DateTimeOffset?> property) =>
        property
            .HasConversion(InstantConverter)
            .HasColumnType("datetimeoffset")
            .HasAnnotation(Annotation, InstantKind);

    private static PropertyBuilder<TAmount> AmountColumn<TEntity, TAmount>(
        EntityTypeBuilder<TEntity> entity, string column, string field, string currencyProperty, string kind, int precision, int scale)
        where TEntity : class
    {
        if (typeof(TEntity).GetProperty(column) is not null)
        {
            entity.Ignore(column);
        }

        return entity.Property<TAmount>(field)
            .HasField(field)
            .HasColumnName(column)
            .HasColumnType(string.Create(CultureInfo.InvariantCulture, $"decimal({precision},{scale})"))
            .HasPrecision(precision, scale)
            .HasAnnotation(Annotation, kind)
            .HasAnnotation(CurrencyOfAmount, currencyProperty);
    }

    /// <summary>The amount of money for a field that <see cref="Amount{TEntity}"/> maps, held in the currency given.</summary>
    public static decimal AmountOf(Money money, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(money);
        return money.Currency.Equals(currency)
            ? money.Amount
            : throw new InvalidOperationException($"Money of {money.Currency.Code} is not an amount of a row of {currency.Code}.");
    }

    /// <summary>The amount of an unrounded amount for a field that <see cref="Unrounded{TEntity}"/> maps, held in the currency given.</summary>
    public static decimal AmountOf(UnroundedAmount unrounded, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(unrounded);
        return unrounded.Currency.Equals(currency)
            ? unrounded.Amount
            : throw new InvalidOperationException($"An unrounded amount of {unrounded.Currency.Code} is not an amount of a row of {currency.Code}.");
    }

    /// <summary>An instant as it is written: with the offset zero, or not at all.</summary>
    public static DateTimeOffset WithZeroOffset(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero
            ? instant
            : throw new ArgumentException("An instant is written with the offset zero.", nameof(instant));
}
