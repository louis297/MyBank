using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MyBank.Platform;

/// <summary>
/// The digest of the rows of a table (CO2 R25): the SHA-256 of every value of every row, each written as the table "How a value is written" of the spec has it. The
/// caller gives the rows in the order of the primary key, and the values of each in the order of the names of their columns.
/// </summary>
public sealed class RowDigest : IDisposable
{
    private const byte EndOfValue = 0x1F;
    private const byte EndOfRow = 0x1E;

    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>How many rows have ended.</summary>
    public long Rows { get; private set; }

    /// <summary>Writes one value.</summary>
    /// <param name="columnType">The type of its column, as the model has it.</param>
    /// <param name="value">The value as SQL Server's client gives it, or null.</param>
    public void Value(string columnType, object? value)
    {
        var written = Writer(columnType);
        if (value is null)
        {
            _hash.AppendData("0"u8);
        }
        else
        {
            _hash.AppendData("1"u8);
            _hash.AppendData(Encoding.UTF8.GetBytes(written(value)));
        }

        _hash.AppendData([EndOfValue]);
    }

    /// <summary>Ends the row.</summary>
    public void EndRow()
    {
        _hash.AppendData([EndOfRow]);
        Rows++;
    }

    /// <summary>The digest, as 64 hexadecimal digits in lower case. Nothing is written afterwards.</summary>
    public string End() => Convert.ToHexStringLower(_hash.GetHashAndReset());

    public void Dispose() => _hash.Dispose();

    /// <summary>How a value of a column of the type is written. A type that the spec's table does not have is a fault: it is not guessed at.</summary>
    private static Func<object, string> Writer(string columnType) => columnType.Split('(')[0] switch
    {
        "tinyint" or "smallint" or "int" or "bigint" => value => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        "decimal" when columnType == "decimal(19,4)" => value => ((decimal)value).ToString("0.0000", CultureInfo.InvariantCulture),
        "nvarchar" or "char" => value => (string)value,
        "date" => value => DateOnly.FromDateTime((DateTime)value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "datetimeoffset" => value => ((DateTimeOffset)value).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
        "binary" => value => Convert.ToHexStringLower((byte[])value),
        _ => throw new InvalidOperationException($"A column of the type {columnType} has no row in the table of how a value is written (CO2)."),
    };
}
