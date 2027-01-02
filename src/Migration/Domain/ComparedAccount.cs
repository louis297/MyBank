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
internal sealed record ComparedFigure(FigureOfARun Figure, BusinessDate? Date, string Core, string Legacy, Verdict Verdict, decimal? Expected, decimal? Allowed)
{
    /// <summary>The word that the new core has to have for a state, or null for an amount and for a state that the legacy bank gives no word for.</summary>
    public string? ExpectedState { get; init; }
}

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

    /// <summary>An account that the new core has to make dormant.</summary>
    public const string Dormant = "AD8";

    /// <summary>How the account is held: as its worst figure is.</summary>
    public Verdict Verdict => Figures.Select(figure => figure.Verdict).DefaultIfEmpty().Max();

    /// <summary>How a figure of the account is held: as on the worst of its dates.</summary>
    public Verdict Of(FigureOfARun figure) => Figures.Where(its => its.Figure == figure).Select(its => its.Verdict).DefaultIfEmpty().Max();

    /// <summary>Holds the figures of an account against each other.</summary>
    public static ComparedAccount Of(AccountOfARun account)
    {
        var (core, legacy) = (account.Core, account.Legacy);
        var payments = core.Payments.Concat(legacy.Payments)
            .Where(payment => payment.Interest != 0 || payment.Tax != 0)
            .Select(payment => payment.Date)
            .Concat(account.InterestOfItsOwn is null ? [] : [account.Dates.PaymentDate]) // The new core has to pay it then, whether either did or not.
            .Distinct()
            .Order()
            .Select(date => PaidOnADate.Of(account, date))
            .ToList();
        var ofThePaymentDate = PaidOnADate.Of(account, account.Dates.PaymentDate);
        var compared = new ComparedAccount(
            account.Number,
            [
                OfTheState(core.State, legacy.State, account.HasToBeDormant),
                OfAmounts(FigureOfARun.OnHold, core.OnHold, legacy.OnHold, expected: 0),
                .. payments.Select(paid => paid.Interest()),
                .. payments.Select(paid => paid.Tax()),
                OfAmounts(FigureOfARun.Balance, core.Balance, legacy.Balance, payments.Sum(paid => paid.Kept)),
            ],
            []);
        return compared with { Rules = [.. compared.RulesOf(account, payments, ofThePaymentDate)] };
    }

    /// <summary>The state that the new core has to have follows from the legacy bank's, and for one that is open from whether the account was due.</summary>
    private static ComparedFigure OfTheState(AccountState core, LegacyState legacy, bool hasToBeDormant)
    {
        AccountState? expected = legacy switch
        {
            LegacyState.Open => hasToBeDormant ? AccountState.Dormant : AccountState.Open,
            LegacyState.Closed => AccountState.Closed,
            _ => null,
        };
        var verdict = core != expected ? Verdict.Different : core == AccountState.Dormant ? Verdict.Explained : Verdict.Equal;
        return new ComparedFigure(FigureOfARun.State, null, WordOf(core), WordOf(legacy), verdict, null, null) { ExpectedState = expected is { } state ? WordOf(state) : null };
    }

    /// <summary>Two amounts, of which the first is above the second by exactly what is expected.</summary>
    private static ComparedFigure OfAmounts(FigureOfARun figure, decimal core, decimal legacy, decimal expected)
    {
        var verdict = core - legacy != expected ? Verdict.Different : expected == 0 ? Verdict.Equal : Verdict.Explained;
        return new ComparedFigure(figure, null, PlainAmount.Text(core), PlainAmount.Text(legacy), verdict, expected, 0);
    }

    /// <summary>The rules that cover the account, in the order of their ids, once its figures are held.</summary>
    private IEnumerable<RuleOfAnAccount> RulesOf(AccountOfARun account, IReadOnlyList<PaidOnADate> payments, PaidOnADate ofThePaymentDate)
    {
        var (interest, tax) = (Of(FigureOfARun.Interest), Of(FigureOfARun.Tax));
        if (account.Rate is null)
        {
            yield return new RuleOfAnAccount(
                NoInterest, (interest, tax) is (Verdict.Explained, not Verdict.Different) or (Verdict.Equal, Verdict.Explained), ofThePaymentDate.CoreInterest);
        }
        else
        {
            if (!account.HasTaxData)
            {
                yield return new RuleOfAnAccount(NoTaxData, tax == Verdict.Explained, payments.Select(paid => paid.CoreTax - paid.LegacyTax).DefaultIfEmpty().Max());
            }

            if (account.Legacy.TaxWithheldBefore > 0)
            {
                yield return new RuleOfAnAccount(TaxWithheldBefore, interest == Verdict.Explained, ofThePaymentDate.InterestOfTheTaxWithheld);
            }

            yield return new RuleOfAnAccount(RoundedInterest, interest == Verdict.Explained, ofThePaymentDate.RoundedAwayOfTheInterest);
            if (account.ChosenRate is not null)
            {
                yield return new RuleOfAnAccount(RoundedTax, tax == Verdict.Explained, payments.Select(paid => paid.RoundedAwayOfTheTax).DefaultIfEmpty().Max());
            }
        }

        if (account.HasToBeDormant && account.Legacy.State == LegacyState.Open)
        {
            yield return new RuleOfAnAccount(Dormant, Of(FigureOfARun.State) == Verdict.Explained, Amount: null);
        }
    }

    private static string WordOf(AccountState state) => state switch
    {
        AccountState.Open => "open",
        AccountState.Dormant => "dormant",
        _ => "closed",
    };

    private static string WordOf(LegacyState state) => state switch
    {
        LegacyState.Open => "open",
        LegacyState.Closed => "closed",
        _ => "notOpened",
    };

    /// <summary>What both cores paid an account on a date and withheld from it. A payment of zero is the same as none (R24).</summary>
    private sealed record PaidOnADate(AccountOfARun Account, BusinessDate Date, decimal CoreInterest, decimal LegacyInterest, decimal CoreTax, decimal LegacyTax)
    {
        /// <summary>
        /// What the margin of <c>AD6</c> has for every account, in minor units: half of one for each core's rounding, half for the figure that the package brought, and
        /// what the accruals of a month round.
        /// </summary>
        private const decimal UnitsOfInterest = 1.5001m;

        /// <summary>The margin of <c>AD3</c> in minor units: half of one for the one rounding of the payment, and what the accruals of a month round.</summary>
        private const decimal UnitsOfInterestOfItsOwn = 0.5001m;

        public static PaidOnADate Of(AccountOfARun account, BusinessDate date)
        {
            var (core, legacy) = (account.Core.Payments.Where(payment => payment.Date == date).ToList(), account.Legacy.Payments.Where(payment => payment.Date == date).ToList());
            return new PaidOnADate(
                account, date, core.Sum(payment => payment.Interest), legacy.Sum(payment => payment.Interest), core.Sum(payment => payment.Tax), legacy.Sum(payment => payment.Tax));
        }

        /// <summary>By how much the payment raised the new core's balance above the legacy bank's.</summary>
        public decimal Kept => CoreInterest - CoreTax - (LegacyInterest - LegacyTax);

        /// <summary><c>e</c>: what the tax that was withheld before the migration earned in the days that the new core accrued for the payment (AD5).</summary>
        private decimal Earned => Account.Legacy.TaxWithheldBefore * (Account.Rate ?? 0) * Account.Dates.DaysBeforeThePayment / InterestOfARun.DaysOfAYearInPercent;

        /// <summary>The same, as it is written.</summary>
        public decimal InterestOfTheTaxWithheld => Written(Earned);

        /// <summary>How far the two amounts of interest are from what <c>AD5</c> expects, as it is written.</summary>
        public decimal RoundedAwayOfTheInterest => Written(OfInterest);

        /// <summary>How far the two amounts of tax are from what <c>AD7</c> expects.</summary>
        public decimal RoundedAwayOfTheTax => Math.Abs(CoreTax - LegacyTax - ExpectedTax);

        private decimal OfInterest => Math.Abs(CoreInterest - LegacyInterest + Earned);

        /// <summary>
        /// The margin of <c>AD6</c>. Fineract works interest out on the interest of earlier months as it was before it was rounded (LG6 R88), so each posting before the
        /// migration adds what half a minor unit earns in the days that the new core accrued for the payment.
        /// </summary>
        private decimal MarginOfInterest => (UnitsOfInterest + (0.5m * PostingsBefore * (Account.Rate ?? 0) * Account.Dates.DaysBeforeThePayment / InterestOfARun.DaysOfAYearInPercent)) * Unit;

        /// <summary><c>k</c>: how often the legacy bank posted interest to the account before the run: on each first day of a month after it was opened.</summary>
        private int PostingsBefore => MonthOf(Account.Dates.First.AddDays(-1)) - MonthOf(Account.FirstOpenedOn);

        private decimal ExpectedTax => (Account.ChosenRate ?? 0) / 100 * (CoreInterest - LegacyInterest);

        /// <summary>The tax of the new core's own interest at the rate that it has for the customer, before it is rounded.</summary>
        private decimal TaxOfItsOwn => Account.RateOfTax / 100 * CoreInterest;

        /// <summary>One minor unit of the currency: 0.01 when it has two decimal places.</summary>
        private decimal Unit => new(1, 0, 0, isNegative: false, scale: (byte)Account.Currency.DecimalPlaces);

        private decimal HalfAUnit => Unit / 2;

        public ComparedFigure Interest()
        {
            if (Date != Account.Dates.PaymentDate)
            {
                return Held(FigureOfARun.Interest, CoreInterest, LegacyInterest, explained: false, expected: 0, allowed: 0);
            }

            return Account.InterestOfItsOwn is { } itsOwn
                ? HeldAlone(FigureOfARun.Interest, CoreInterest, LegacyInterest, itsOwn, UnitsOfInterestOfItsOwn * Unit, theLegacyBankDoesNone: true)
                : Held(FigureOfARun.Interest, CoreInterest, LegacyInterest, OfInterest <= MarginOfInterest, Written(-Earned), Written(MarginOfInterest));
        }

        public ComparedFigure Tax() =>
            Account.Rate is null ? HeldAlone(FigureOfARun.Tax, CoreTax, LegacyTax, TaxOfItsOwn, HalfAUnit, theLegacyBankDoesNone: true)
            : !Account.HasTaxData ? HeldAlone(FigureOfARun.Tax, CoreTax, LegacyTax, TaxOfItsOwn, HalfAUnit)
            : Account.ChosenRate is not null ? Held(FigureOfARun.Tax, CoreTax, LegacyTax, RoundedAwayOfTheTax <= Unit, ExpectedTax, Unit)
            : Held(FigureOfARun.Tax, CoreTax, LegacyTax, explained: false, expected: 0, allowed: 0);

        private ComparedFigure Held(FigureOfARun figure, decimal core, decimal legacy, bool explained, decimal? expected, decimal? allowed) => new(
            figure, Date, PlainAmount.Text(core), PlainAmount.Text(legacy), core == legacy ? Verdict.Equal : explained ? Verdict.Explained : Verdict.Different, expected, allowed);

        /// <summary>
        /// A figure that is held to what the new core has to do by its own rules, and not to the legacy bank's: two that are the same are different when the core's is
        /// not what it has to be. A legacy bank that does not do the thing at all has none of it.
        /// </summary>
        private ComparedFigure HeldAlone(FigureOfARun figure, decimal core, decimal legacy, decimal itsOwn, decimal allowed, bool theLegacyBankDoesNone = false)
        {
            var verdict = Math.Abs(core - itsOwn) > allowed || (theLegacyBankDoesNone && legacy != 0) ? Verdict.Different : core == legacy ? Verdict.Equal : Verdict.Explained;
            return new ComparedFigure(figure, Date, PlainAmount.Text(core), PlainAmount.Text(legacy), verdict, Written(itsOwn - legacy), allowed);
        }

        private static int MonthOf(BusinessDate date) => (date.ToDateOnly().Year * 12) + date.ToDateOnly().Month;

        /// <summary>An amount whose decimals may not end, as the core keeps one that is not rounded to money. Only what is written is so: no figure is held by it.</summary>
        private decimal Written(decimal amount) => UnroundedAmount.FromCalculation(amount, Account.Currency).Amount;
    }
}
