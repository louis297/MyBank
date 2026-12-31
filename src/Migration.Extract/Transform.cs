namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R5 to R8: the transform. It carries out the mapping spec and its eleven cleansing rules (MG2 R20 to R38), and nothing else
/// decides what a package holds. It is given an extract as the reader read it, and nothing else. It goes through every record
/// before it gives anything, so every stop is listed.
/// </summary>
internal static class Transform
{
    public static Transformed Of(ExtractAsRead extract)
    {
        var done = new WhatWasDone();

        // MG2 R21: an account is taken on when it is active, and a customer is brought when one of its accounts is taken on.
        var takenOn = extract.Records[DataFile.Accounts].Where(account => account.Text("status") == LegacyCodes.Active).ToList();
        var customers = CustomerTransform.Of(extract, takenOn, done);
        return done.Stops.Count > 0 ? new Transformed.Stopped(done.Stops) : new Transformed.Brought(customers, [], done.Rules);
    }
}

/// <summary>What the transform gathers on its way: every stop, and what each cleansing rule named.</summary>
internal sealed class WhatWasDone
{
    private const int NumberOfRules = 11;

    private readonly HashSet<Stop> _stops = [];
    private readonly List<string>[] _named = [.. Enumerable.Range(0, NumberOfRules).Select(_ => new List<string>())];

    /// <summary>Every stop, in the ordinal order of the lines.</summary>
    public IReadOnlyList<Stop> Stops => [.. _stops.OrderBy(stop => stop.Line, StringComparer.Ordinal)];

    /// <summary>The eleven cleansing rules, in the order of their numbers, also one that held for no record.</summary>
    public IReadOnlyList<CleansingRule> Rules => [.. _named.Select((named, at) => new CleansingRule($"CR{ProfileText.Number(at + 1)}", [.. named.Order(StringComparer.Ordinal)], []))];

    /// <summary>R7: no row of the mapping and no cleansing rule covers a record.</summary>
    public void Stop(string word, string key, params string[] beside) => _stops.Add(new Stop(word, ProfileText.Key(key), ProfileText.Last(string.Join(' ', beside))));

    /// <summary>R6: a cleansing rule, by its number, held for a record.</summary>
    public void Named(int rule, string key, params string[] beside) => _named[rule - 1].Add(string.Join(' ', [ProfileText.Key(key), .. beside]));
}
