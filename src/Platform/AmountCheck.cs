using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MyBank.Primitives;

namespace MyBank.Platform;

/// <summary>
/// Reads every amount of a row back into money of the row's currency (CH2 R7): a stored amount that its currency
/// cannot hold fails when the row is read. An amount that is absent is held to nothing, and neither is an unrounded amount: its column holds
/// nothing that is none (PE2 R4).
/// </summary>
internal sealed class AmountCheck : IMaterializationInterceptor
{
    public static readonly AmountCheck Instance = new();

    public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
    {
        foreach (var property in materializationData.EntityType.GetProperties())
        {
            if (property.FindAnnotation(Columns.Annotation)?.Value is not Columns.AmountKind
                || property.FindAnnotation(Columns.CurrencyOfAmount)?.Value is not string currencyProperty)
            {
                continue;
            }

            if (property.GetGetter().GetClrValue(entity) is not decimal amount)
            {
                continue;
            }

            var currency = (Currency)materializationData.EntityType.FindProperty(currencyProperty)!.GetGetter().GetClrValue(entity)!;
            if (!Money.TryOf(amount, currency, out _))
            {
                throw new InvalidOperationException(
                    $"The column {property.GetColumnName()} of {materializationData.EntityType.GetSchema()}.{materializationData.EntityType.GetTableName()} holds an amount that {currency.Code} cannot hold.");
            }
        }

        return entity;
    }
}
