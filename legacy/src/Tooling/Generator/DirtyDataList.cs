using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>MG6 R30: the kinds of dirty data, in the order of the list.</summary>
public enum DirtyKind
{
    /// <summary>An account on <c>SNZD</c> that was opened before the rate changed, once it has changed.</summary>
    RateChanged,

    /// <summary>An account that was opened, and last used, long before the first business date.</summary>
    LongUnused,

    /// <summary>An account that was paid out and closed, and was not posted interest afterwards.</summary>
    ClosedWithInterest,

    /// <summary>An account that was paid out and closed, and was posted interest afterwards.</summary>
    ClosedWithBalance,

    /// <summary>An account that was blocked.</summary>
    Blocked,

    /// <summary>An account that was applied for and left.</summary>
    NeverActivated,

    /// <summary>An account with a transaction that was undone.</summary>
    Undone,

    /// <summary>An account with a transaction that was booked on a later business date than its date.</summary>
    BackDated,

    /// <summary>A customer that is a second number.</summary>
    SamePerson,

    /// <summary>A customer with no tax number.</summary>
    NoTaxNumber,

    /// <summary>A customer whose tax number fails the check.</summary>
    TaxNumberFails,

    /// <summary>A customer whose tax number is spelled with hyphens.</summary>
    TaxNumberSpelled,

    /// <summary>A customer whose tax number is a text.</summary>
    TaxNumberText,

    /// <summary>An account whose balance was written below zero.</summary>
    BelowZero,

    /// <summary>An account whose balance was given a fraction.</summary>
    Fraction,
}

/// <summary>MG6 R30: one record of one kind: its customer number or its account number, and what the line names besides.</summary>
public sealed record DirtyRecord(DirtyKind Kind, string Number, string? Beside = null)
{
    /// <summary>The word of a kind, as the list has it.</summary>
    public static string Word(DirtyKind kind) => kind switch
    {
        DirtyKind.RateChanged => "rate-changed",
        DirtyKind.LongUnused => "long-unused",
        DirtyKind.ClosedWithInterest => "closed-with-interest",
        DirtyKind.ClosedWithBalance => "closed-with-balance",
        DirtyKind.Blocked => "blocked",
        DirtyKind.NeverActivated => "never-activated",
        DirtyKind.Undone => "undone",
        DirtyKind.BackDated => "back-dated",
        DirtyKind.SamePerson => "same-person",
        DirtyKind.NoTaxNumber => "no-tax-number",
        DirtyKind.TaxNumberFails => "tax-number-fails",
        DirtyKind.TaxNumberSpelled => "tax-number-spelled",
        DirtyKind.TaxNumberText => "tax-number-text",
        DirtyKind.BelowZero => "below-zero",
        DirtyKind.Fraction => "fraction",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The record's line of the list, without its line feed.</summary>
    public string Line => Beside is null ? $"{Word(Kind)} {Number}" : $"{Word(Kind)} {Number} {Beside}";
}

/// <summary>
/// MG6 R30: what was made of dirty data in a bank, as at the close of a business date. It is worked out from the input
/// and the date alone, and asks nothing of Fineract. It is for the tooling's own checks and for a hand: the migration
/// tool is never given it (R31).
/// </summary>
public sealed record DirtyDataList(IReadOnlyList<DirtyRecord> Records)
{
    /// <summary>One line for each record, each ending with a line feed.</summary>
    public string Text => string.Concat(Records.Select(record => record.Line + "\n"));

    /// <summary>The list of a bank as at a business date, which is not before its first.</summary>
    public static DirtyDataList Of(BankInput input, DateOnly date)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(date, input.FirstBusinessDate);
        if (!input.DirtyData)
        {
            return new([]);
        }

        var plans = Generator.Plans(input).TakeWhile(plan => plan.Date <= date).ToList();
        var records = plans.SelectMany(plan => plan.Steps.SelectMany(step => RecordsOf(input, date, plan.Date, step)))
            .Concat(ImpossibleState.Of(input, plans).Select(state => state.Record));
        return new([.. records.OrderBy(record => record.Kind).ThenBy(record => record.Line, StringComparer.Ordinal)]);
    }

    /// <summary>The records that a step of a plan up to <paramref name="date"/> makes. A record is in every kind that is true of it.</summary>
    private static IEnumerable<DirtyRecord> RecordsOf(BankInput input, DateOnly date, DateOnly planned, Step step)
    {
        var number = step.Account?.Number.ToString() ?? step.Customer?.Number ?? string.Empty;
        switch (step.Kind)
        {
            case StepKind.OpenAccount:
                var changesOn = Generator.RateChangesOn(input);
                if (step.Account!.Product.ShortName == "SNZD" && planned < changesOn && changesOn <= date)
                {
                    yield return new(DirtyKind.RateChanged, number, step.Account.Product.NominalAnnualInterestRate.ToString(CultureInfo.InvariantCulture));
                }

                if (step.Account.Fate is Fate.LongUnused unused)
                {
                    yield return new(DirtyKind.LongUnused, number, BusinessDates.Text(unused.Day));
                }

                break;
            case StepKind.ClosePaid:
                var posted = step.Account!.Fate is Fate.Closed { InterestOn: { } interestOn } && interestOn <= date;
                yield return new(posted ? DirtyKind.ClosedWithBalance : DirtyKind.ClosedWithInterest, number, BusinessDates.Text(planned));
                break;
            case StepKind.Block:
                yield return new(DirtyKind.Blocked, number, step.Block!.Word);
                break;
            case StepKind.ApplyAccount:
                yield return new(DirtyKind.NeverActivated, number);
                break;
            case StepKind.Undo:
                yield return new(DirtyKind.Undone, number, step.Undoes!.Reference);
                break;
            case StepKind.Deposit or StepKind.Withdrawal when step.Dated is not null:
                yield return new(DirtyKind.BackDated, number, step.Reference);
                break;
            case StepKind.OpenCustomer:
                if (step.Customer!.SecondNumberOf is { } first)
                {
                    yield return new(DirtyKind.SamePerson, number, first.Number);
                }

                if (KindOf(step.Customer.TaxNumberForm) is { } kind)
                {
                    yield return new(kind, number);
                }

                break;
        }
    }

    private static DirtyKind? KindOf(TaxNumberForm form) => form switch
    {
        TaxNumberForm.None => DirtyKind.NoTaxNumber,
        TaxNumberForm.Fails => DirtyKind.TaxNumberFails,
        TaxNumberForm.Spelled => DirtyKind.TaxNumberSpelled,
        TaxNumberForm.Text => DirtyKind.TaxNumberText,
        _ => null,
    };
}
