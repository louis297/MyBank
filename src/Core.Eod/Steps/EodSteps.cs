using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;

namespace MyBank.Core.Eod.Steps;

/// <summary>The step list (PE3 R11): the steps of a run, in the one order in which every run takes them. No two have one name.</summary>
public sealed class EodSteps
{
    public EodSteps(IEnumerable<IEodStep> steps)
    {
        List = [.. steps];
        if (List.GroupBy(step => step.Name).FirstOrDefault(group => group.Count() > 1) is { Key: var name })
        {
            throw new ArgumentException($"Two steps of EOD have the name {name}.", nameof(steps));
        }
    }

    /// <summary>
    /// The list of the bank, which every host composes. What is paid on a date is paid before the date accrues (PE2 R24), and what its back-dated postings change
    /// of the interest of earlier days comes after that (PE6 R15). The accounts that nobody has used are made dormant before the books are proved (PE5 R11). A step that a later item adds, and that books to an account, comes before the accruals. The
    /// proof step is the last.
    /// </summary>
    public static EodSteps OfTheBank(Paying paying, Accruing accruing, Adjusting adjusting, MakingDormant makingDormant, BooksProving proving) =>
        new([new PayInterestStep(paying), new AccrueInterestStep(accruing), new AdjustInterestStep(adjusting), new MakeDormantStep(makingDormant), new ProofStep(proving)]);

    public IReadOnlyList<IEodStep> List { get; }

    /// <summary>The names of the steps, in order.</summary>
    public IReadOnlyList<StepName> Names => [.. List.Select(step => step.Name)];
}
