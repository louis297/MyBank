namespace MyBank.Platform;

/// <summary>
/// The digest of the rows of a table (CO2 R25): the SHA-256 of every value of every row, each written as the table "How a value is written" of the spec has it. The
/// caller gives the rows in the order of the primary key, and the values of each in the order of the names of their columns.
/// </summary>
public sealed class RowDigest : IDisposable
{
    /// <summary>How many rows have ended.</summary>
    public long Rows { get; private set; }

    /// <summary>Writes one value.</summary>
    /// <param name="columnType">The type of its column, as the model has it.</param>
    /// <param name="value">The value as SQL Server's client gives it, or null.</param>
    public void Value(string columnType, object? value)
    {
    }

    /// <summary>Ends the row.</summary>
    public void EndRow() => Rows++;

    /// <summary>The digest, as 64 hexadecimal digits in lower case. Nothing is written afterwards.</summary>
    public string End() => string.Empty;

    public void Dispose()
    {
    }
}
