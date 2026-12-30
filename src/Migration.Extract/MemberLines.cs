using System.Globalization;

namespace MyBank.Migration.Extract;

/// <summary>MG2 R6 to R8: what a data profile says of one member of a file: how often it is empty, and by its kind what it holds.</summary>
internal static class MemberLines
{
    public static IEnumerable<string> Of(string file, MemberOf member, IReadOnlyList<ReadRecord> records)
    {
        var named = $"{file} {member.Name}";
        var values = records.Select(record => record[member.Name]).Where(value => !IsEmpty(value)).ToList();
        var line = $"member {named} {member.Kind.ToString().ToLowerInvariant()} empty {ProfileText.Number(records.Count - values.Count)}";
        return values.Count == 0 ? [line] : [line, .. Held(named, member.Kind, values)];
    }

    /// <summary>MG2, "Rules": null, or a text of no characters. An object with no pair has nothing either.</summary>
    private static bool IsEmpty(object? value) => value is null or "" or IReadOnlyList<(string Name, string Value)> { Count: 0 };

    private static IEnumerable<string> Held(string named, MemberKind kind, IReadOnlyList<object?> values) => kind switch
    {
        MemberKind.Key => [Keys(named, [.. values.Cast<string>().Distinct().Order(StringComparer.Ordinal)])],
        MemberKind.Code => Counted(values.SelectMany(Codes)).Select(code => $"value {named} {ProfileText.Number(code.Records)} {ProfileText.Last(code.Text)}"),
        MemberKind.Date => [$"dates {named} {Member.Written(values.Cast<DateOnly>().Min())} {Member.Written(values.Cast<DateOnly>().Max())}"],
        MemberKind.Amount => [Amounts(named, [.. values.Cast<ReadAmount>().Select(amount => amount.Value)])],
        MemberKind.Text => Texts(named, [.. values.Cast<string>()]),
        _ => throw new InvalidOperationException(),
    };

    private static string Keys(string named, IReadOnlyList<string> keys) => $"keys {named} {ProfileText.Number(keys.Count)} {ProfileText.Key(keys[0])} {ProfileText.Key(keys[^1])}";

    private static string Amounts(string named, IReadOnlyList<decimal> amounts) =>
        $"amounts {named} {ReadAmount.Plain(amounts.Min())} {ReadAmount.Plain(amounts.Max())} below-zero {ProfileText.Number(amounts.Count(amount => amount < 0))} places {ProfileText.Number(amounts.Max(ReadAmount.Places))}";

    /// <summary>R8: the lengths and the shapes of a text, and no value.</summary>
    private static IEnumerable<string> Texts(string named, IReadOnlyList<string> texts)
    {
        var lengths = texts.Select(text => text.EnumerateRunes().Count()).ToList();
        return
        [
            $"lengths {named} {ProfileText.Number(lengths.Min())} {ProfileText.Number(lengths.Max())}",
            .. Counted(texts.Select(Shape.Of)).Select(shape => $"shape {named} {ProfileText.Number(shape.Records)} {ProfileText.Last(shape.Text)}"),
        ];
    }

    /// <summary>The values that a code has in one record, written as the extract has them: one, or each pair of an object.</summary>
    private static IEnumerable<string> Codes(object? value) => value switch
    {
        string text => [text],
        bool flag => [flag ? "true" : "false"],
        long number => [number.ToString(CultureInfo.InvariantCulture)],
        ReadAmount rate => [rate.Text],
        IReadOnlyList<(string Name, string Value)> pairs => pairs.Select(pair => $"{pair.Name}={pair.Value}"),
        _ => throw new InvalidOperationException(),
    };

    private static IEnumerable<(string Text, int Records)> Counted(IEnumerable<string> texts) =>
        texts.GroupBy(text => text, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => (group.Key, group.Count()));
}
