using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// MG8 R17 and R18: the business of a parallel run in the new core: what the core is asked for each step of the plans, or that it is asked nothing, and which
/// accounts leave the run. It follows from the plans and from the accounts of the package alone, so <c>forward</c> and <c>compare</c> work out the same.
/// </summary>
internal sealed class BusinessOfARun
{
    private readonly ILookup<AccountNumber, StepOfARun> _ofMoney;
    private readonly HashSet<GeneratorReference> _undone;

    private BusinessOfARun(DatesOfARun dates, IReadOnlyList<StepOfARun> steps, IReadOnlyList<Leaving> left, IReadOnlyList<AccountNumber> notTakenOn)
    {
        (Dates, Steps, Left, NotTakenOn) = (dates, steps, left, notTakenOn);
        _ofMoney = steps.Where(its => its.Asked is AskedOfTheCore.Credit or AskedOfTheCore.Debit).ToLookup(its => its.Step.Account!);
        _undone = [.. steps.Select(its => its.Asked).OfType<AskedOfTheCore.Reverse>().Select(asked => asked.Posting)];
    }

    public DatesOfARun Dates { get; }

    /// <summary>Every step of the plans, in their order.</summary>
    public IReadOnlyList<StepOfARun> Steps { get; }

    /// <summary>The accounts that leave the run, in the order of the account numbers.</summary>
    public IReadOnlyList<Leaving> Left { get; }

    /// <summary>The accounts that a step names and the package does not bring, in the order of the account numbers.</summary>
    public IReadOnlyList<AccountNumber> NotTakenOn { get; }

    /// <summary>The business of some plans for the accounts that were taken on.</summary>
    /// <param name="takenOn">The accounts of the package.</param>
    /// <param name="plans">The plans.</param>
    public static BusinessOfARun Of(IEnumerable<AccountNumber> takenOn, PlansOfARun plans)
    {
        var inTheRun = takenOn.ToHashSet();
        var datesOfTheRun = plans.Steps.Where(step => step.Kind is StepKind.Deposit or StepKind.Withdrawal).ToDictionary(step => step.Reference, step => step.ValueDate);
        var (left, notTakenOn, steps) = (new Dictionary<AccountNumber, Leaving>(), new HashSet<AccountNumber>(), new List<StepOfARun>());
        foreach (var step in plans.Steps)
        {
            steps.Add(new StepOfARun(step, AskedFor(step)));
        }

        return new BusinessOfARun(
            plans.Dates,
            steps,
            [.. left.Values.OrderBy(its => its.Account.Value, StringComparer.Ordinal)],
            [.. notTakenOn.OrderBy(number => number.Value, StringComparer.Ordinal)]);

        AskedOfTheCore AskedFor(Step step)
        {
            if (step.Account is not { } account)
            {
                return new AskedOfTheCore.Nothing(WhyNothing.NoAccount);
            }

            if (!inTheRun.Contains(account))
            {
                notTakenOn.Add(account);
                return new AskedOfTheCore.Nothing(WhyNothing.NotTakenOn);
            }

            if (left.ContainsKey(account))
            {
                return new AskedOfTheCore.Nothing(WhyNothing.LeftTheRun);
            }

            if (WritesHistoryAnew(step))
            {
                left.Add(account, new Leaving(account, Leaving.HistoryWrittenAnew, step));
                return new AskedOfTheCore.Nothing(WhyNothing.LeftTheRun);
            }

            if (step.Kind == StepKind.ClosePaid)
            {
                left.Add(account, new Leaving(account, Leaving.PaidOutAndClosed, step));
            }

            return Business(step, account);
        }

        bool WritesHistoryAnew(Step step)
        {
            // A transaction that no plan of the run holds was booked before the run, and has no date here.
            var date = step.Kind == StepKind.Undo ? datesOfTheRun.TryGetValue(step.Names!, out var its) ? its : (BusinessDate?)null : step.ValueDate;
            return date is null || date < plans.Dates.First || date < FirstOfTheMonth(step.BookedOn);
        }
    }

    /// <summary>The steps of one date.</summary>
    public IReadOnlyList<StepOfARun> Of(BusinessDate date) => [.. Steps.Where(its => its.Step.BookedOn == date)];

    /// <summary>
    /// The business dates on which the core is asked for money to come or go on an account: a customer's use of it (PE5 R7). One that is undone later was a use, and the
    /// undoing is none.
    /// </summary>
    public IReadOnlyList<BusinessDate> UsesOf(AccountNumber account) => [.. _ofMoney[account].Select(its => its.Step.BookedOn).Distinct()];

    /// <summary>
    /// What comes to an account and goes from it in the run, by its value date. What a later step undoes is left out: the core makes the interest what it would have been
    /// without it, in the same payment (PE6 R12).
    /// </summary>
    public IReadOnlyList<MovementOfARun> MovementsOf(AccountNumber account) =>
    [
        .. _ofMoney[account].Where(its => !_undone.Contains(its.Step.Reference)).Select(its => new MovementOfARun(
            its.Step.ValueDate, its.Asked is AskedOfTheCore.Credit ? its.Step.Amount!.Amount : -its.Step.Amount!.Amount)),
    ];

    /// <summary>What the core is asked for a step on an account of the run that writes no history anew.</summary>
    private static AskedOfTheCore Business(Step step, AccountNumber account) => step.Kind switch
    {
        StepKind.Deposit => new AskedOfTheCore.Credit(account, step.Amount!, step.Dated),
        StepKind.Withdrawal => new AskedOfTheCore.Debit(account, step.Amount!, step.Dated),
        StepKind.Hold => new AskedOfTheCore.PlaceHold(account, step.Amount!),
        StepKind.Release => new AskedOfTheCore.ReleaseHold(account, step.Names!),
        StepKind.Undo => new AskedOfTheCore.Reverse(step.Names!),
        StepKind.Block => new AskedOfTheCore.Freeze(account, step.Blocked == BlockedFor.Debits ? FreezeBlocks.Debits : FreezeBlocks.AllActivity),
        StepKind.Close => new AskedOfTheCore.Close(account),
        StepKind.ClosePaid => new AskedOfTheCore.PayOutAndClose(account),
        _ => new AskedOfTheCore.Nothing(WhyNothing.NoBusiness),
    };

    private static BusinessDate FirstOfTheMonth(BusinessDate date) => BusinessDate.Of(date.ToDateOnly().Year, date.ToDateOnly().Month, 1);
}

/// <summary>A step of a plan, and what the new core is asked for it.</summary>
internal sealed record StepOfARun(Step Step, AskedOfTheCore Asked);

/// <summary>What the new core is asked for a step (MG8, "What the new core is asked").</summary>
internal abstract record AskedOfTheCore
{
    private AskedOfTheCore()
    {
    }

    /// <summary>A credit of the account, against the settlement account of its currency.</summary>
    public sealed record Credit(AccountNumber Account, Money Amount, BusinessDate? ValueDate) : AskedOfTheCore;

    /// <summary>A debit of the account, against the settlement account of its currency.</summary>
    public sealed record Debit(AccountNumber Account, Money Amount, BusinessDate? ValueDate) : AskedOfTheCore;

    public sealed record PlaceHold(AccountNumber Account, Money Amount) : AskedOfTheCore;

    /// <summary>The release of the hold in place whose stated reason ends with a generator reference.</summary>
    public sealed record ReleaseHold(AccountNumber Account, GeneratorReference Hold) : AskedOfTheCore;

    /// <summary>A reversal of the posting whose posting reference is a generator reference.</summary>
    public sealed record Reverse(GeneratorReference Posting) : AskedOfTheCore;

    public sealed record Freeze(AccountNumber Account, FreezeBlocks Blocks) : AskedOfTheCore;

    /// <summary>A change of the state to <c>closed</c>, of an account that never held money.</summary>
    public sealed record Close(AccountNumber Account) : AskedOfTheCore;

    /// <summary>The interest off the cycle, a debit of the whole balance, and a change of the state to <c>closed</c>.</summary>
    public sealed record PayOutAndClose(AccountNumber Account) : AskedOfTheCore;

    /// <summary>No use case is called.</summary>
    public sealed record Nothing(WhyNothing Why) : AskedOfTheCore;
}

/// <summary>Why the new core is asked nothing for a step.</summary>
internal enum WhyNothing
{
    /// <summary>The step names no account.</summary>
    NoAccount,

    /// <summary>The package does not bring the account.</summary>
    NotTakenOn,

    /// <summary>The account left the run, at this step or before it.</summary>
    LeftTheRun,

    /// <summary>The step is of a kind that the new core has no business for.</summary>
    NoBusiness,
}

/// <summary>An account that leaves the run (R18).</summary>
/// <param name="Account">Its number.</param>
/// <param name="Rule">The rule that names it: <c>AD1</c> or <c>AD2</c>.</param>
/// <param name="Step">The step at which it leaves.</param>
internal sealed record Leaving(AccountNumber Account, string Rule, Step Step)
{
    /// <summary>A step that writes history anew.</summary>
    public const string HistoryWrittenAnew = "AD1";

    /// <summary>A step that pays the account out and closes it.</summary>
    public const string PaidOutAndClosed = "AD2";
}
