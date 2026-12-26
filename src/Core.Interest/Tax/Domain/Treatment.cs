using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>Why an interest payment is taxed as it is (PE4 R8). The words are the kernel's, whatever the tax rule.</summary>
public enum Treatment
{
    /// <summary>The rate is the one that the customer chose.</summary>
    ChosenRate,

    /// <summary>The tax rule gave the rate, to a customer who chose none.</summary>
    DefaultRate,

    /// <summary>The tax rule gave the rate, because the bank holds no tax number of the customer.</summary>
    NoTaxNumber,

    /// <summary>Nothing is withheld, and there is no rate.</summary>
    Exempt,
}

/// <summary>The words of the treatments, which the table, the log, a metric and the operator routes write.</summary>
public static class Treatments
{
    private static readonly (Treatment Value, string Word)[] All =
    [
        (Treatment.ChosenRate, "chosenRate"), (Treatment.DefaultRate, "defaultRate"), (Treatment.NoTaxNumber, "noTaxNumber"), (Treatment.Exempt, "exempt"),
    ];

    /// <summary>The word of the treatment.</summary>
    public static string Word(this Treatment treatment) => All.Single(pair => pair.Value == treatment).Word;

    /// <summary>The treatment that the word names, matched exactly, or false when it names none.</summary>
    public static bool TryOf(string? word, [NotNullWhen(true)] out Treatment? treatment)
    {
        treatment = All.Where(pair => string.Equals(pair.Word, word, StringComparison.Ordinal)).Select(pair => (Treatment?)pair.Value).SingleOrDefault();
        return treatment is not null;
    }
}
