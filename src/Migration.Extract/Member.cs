using System.Globalization;
using System.Text.Json;

namespace MyBank.Migration.Extract;

/// <summary>
/// One place in an answer of Fineract: the request that was answered, the path of the member in the answer, and what stands
/// there. A member that Fineract leaves out and one that it gives as <c>null</c> are both nothing (MG4 R23). A member in
/// another form than the one asked for stops the extract, as unexpected (R7), and the failure names the member and not its value.
/// </summary>
internal readonly record struct Member(string Request, string Path, JsonElement Value)
{
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>What stands where no answer gives anything.</summary>
    public static Member Nothing { get; } = new(string.Empty, string.Empty, default);

    public bool IsNothing => Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;

    /// <summary>The member of that name. Below nothing there is nothing.</summary>
    public Member this[string name]
    {
        get
        {
            var path = Path.Length == 0 ? name : $"{Path}.{name}";
            return Value.ValueKind == JsonValueKind.Object ? new Member(Request, path, Value.TryGetProperty(name, out var value) ? value : default)
                : IsNothing ? new Member(Request, path, default)
                : throw Unexpected("an object");
        }
    }

    /// <summary>The entries of an array.</summary>
    public IReadOnlyList<Member> Entries()
    {
        if (Value.ValueKind != JsonValueKind.Array)
        {
            throw Unexpected("an array");
        }

        var (request, path) = (Request, Path);
        return [.. Value.EnumerateArray().Select((entry, at) => new Member(request, $"{path}[{at.ToString(CultureInfo.InvariantCulture)}]", entry))];
    }

    /// <summary>The members of an object, by their names. Nothing has none.</summary>
    public IReadOnlyList<(string Name, Member Member)> Members()
    {
        var at = this;
        return IsNothing ? []
            : Value.ValueKind == JsonValueKind.Object ? [.. Value.EnumerateObject().Select(member => (member.Name, at[member.Name]))]
            : throw Unexpected("an object");
    }

    public string Text() => TextOrNull() ?? throw Unexpected("a text");

    public string? TextOrNull()
    {
        if (IsNothing)
        {
            return null;
        }

        try
        {
            return Value.ValueKind == JsonValueKind.String ? Value.GetString() : throw Unexpected("a text");
        }
        catch (InvalidOperationException)
        {
            // Half of a character, written with an escape.
            throw Unexpected("a text");
        }
    }

    public Amount Amount() => AmountOrNull() ?? throw Unexpected("an amount");

    public Amount? AmountOrNull() =>
        IsNothing ? null
        : Value.ValueKind == JsonValueKind.Number && Extract.Amount.Of(Value.GetRawText()) is { } amount ? amount
        : throw Unexpected("an amount of digits, with a point or none");

    public long Whole() => Value.ValueKind == JsonValueKind.Number && Value.TryGetInt64(out var number) ? number : throw Unexpected("a whole number");

    public bool Flag() => Value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Unexpected("true or false"),
    };

    /// <summary>
    /// A date as it is written into a file (R23): an array of three numbers as <c>yyyy-MM-dd</c>, and a text as that text.
    /// </summary>
    public string? DateOrNull() =>
        IsNothing ? null
        : Value.ValueKind == JsonValueKind.String ? Text()
        : TryDay(out var day) ? Written(day)
        : throw Unexpected("a date");

    public string Date() => DateOrNull() ?? throw Unexpected("a date");

    /// <summary>The day of a date, in either of its two forms, to be compared with another.</summary>
    public DateOnly? DayOrNull() => IsNothing ? null : TryDay(out var day) ? day : throw Unexpected("a date");

    public DateOnly Day() => DayOrNull() ?? throw Unexpected("a date");

    /// <summary>Whether a date stands here, in either of its two forms.</summary>
    public bool TryDay(out DateOnly day)
    {
        day = default;
        if (Value.ValueKind == JsonValueKind.String)
        {
            return DateOnly.TryParseExact(Value.GetRawText().Trim('"'), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        }

        if (Value.ValueKind != JsonValueKind.Array || Value.GetArrayLength() != 3
            || !TryPart(0, out var year) || !TryPart(1, out var month) || !TryPart(2, out var dayOfMonth)
            || year is < 1 or > 9999 || month is < 1 or > 12 || dayOfMonth < 1 || dayOfMonth > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        day = new DateOnly(year, month, dayOfMonth);
        return true;
    }

    public static string Written(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    private bool TryPart(int at, out int part)
    {
        part = 0;
        return Value[at].ValueKind == JsonValueKind.Number && Value[at].TryGetInt32(out part);
    }

    private ReadStopped Unexpected(string wanted) =>
        new($"GET {Request}: Fineract gave an unexpected answer: {(Path.Length == 0 ? "its body" : Path)} is not {wanted}.");
}
