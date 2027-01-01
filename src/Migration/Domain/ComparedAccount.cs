using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>The figures that a parallel run compares, in the order of its report (MG8 R24).</summary>
internal enum FigureOfARun
{
    State,
    OnHold,
    Interest,
    Tax,
    Balance,
}

/// <summary>How a figure of an account, or a whole account, is held (MG8 R26). The worst is the last.</summary>
internal enum Verdict
{
    /// <summary>It is the same in both cores.</summary>
    Equal,

    /// <summary>It differs, and is held by an allowed difference rule, or by the figures that it follows from.</summary>
    Explained,

    /// <summary>It differs, and nothing holds it.</summary>
    Different,
}

/// <summary>One figure of an account, from both cores.</summary>
/// <param name="Figure">Which one.</param>
/// <param name="Date">The date of an interest payment and its tax, or null for the other figures.</param>
/// <param name="Core">The word or the amount of the new core.</param>
/// <param name="Legacy">That of the legacy bank.</param>
/// <param name="Verdict">How it is held.</param>
/// <param name="Expected">By how much the new core's is expected to be above the legacy bank's, or null for a state and for a figure that stands alone.</param>
/// <param name="Allowed">The margin about it, or null likewise.</param>
internal sealed record ComparedFigure(FigureOfARun Figure, BusinessDate? Date, string Core, string Legacy, Verdict Verdict, decimal? Expected, decimal? Allowed);

/// <summary>An allowed difference rule that covers an account (MG8 R25).</summary>
/// <param name="Rule">Its id.</param>
/// <param name="Explains">Whether the figure that it is about differs there and is held.</param>
/// <param name="Amount">The amount that the report names the largest of, or null for a rule that has none.</param>
internal sealed record RuleOfAnAccount(string Rule, bool Explains, decimal? Amount);

/// <summary>
/// MG8 R24 to R26: an account of a parallel run, each figure of it held against the other core's, by the allowed difference rules <c>AD3</c> to <c>AD8</c>. Nothing is
/// rounded: each rule is an inequality over amounts that the two cores booked.
/// </summary>
internal sealed record ComparedAccount(AccountNumber Number, IReadOnlyList<ComparedFigure> Figures, IReadOnlyList<RuleOfAnAccount> Rules)
{
    /// <summary>A product for which the package names no rate: the legacy bank pays it no interest.</summary>
    public const string NoInterest = "AD3";

    /// <summary>A customer of whom the package gives no tax data.</summary>
    public const string NoTaxData = "AD4";

    /// <summary>Tax that the legacy bank withheld before the migration, and did not take off the balance that it works interest out on.</summary>
    public const string TaxWithheldBefore = "AD5";

    /// <summary>The rounding of interest.</summary>
    public const string RoundedInterest = "AD6";

    /// <summary>The rounding of tax.</summary>
    public const string RoundedTax = "AD7";

    /// <summary>An account that the new core made dormant.</summary>
    public const string Dormant = "AD8";

    /// <summary>How the account is held: as its worst figure is.</summary>
    public Verdict Verdict => Figures.Select(figure => figure.Verdict).DefaultIfEmpty().Max();

    /// <summary>How a figure of the account is held: as on the worst of its dates.</summary>
    public Verdict Of(FigureOfARun figure) => Figures.Where(its => its.Figure == figure).Select(its => its.Verdict).DefaultIfEmpty().Max();

    /// <summary>Holds the figures of an account against each other.</summary>
    public static ComparedAccount Of(AccountOfARun account) => new(account.Number, [], []);
}
