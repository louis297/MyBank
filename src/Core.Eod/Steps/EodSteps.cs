using MyBank.Core.Eod.Domain;

namespace MyBank.Core.Eod.Steps;

/// <summary>The step list (PE3 R11): the steps of a run, in the one order in which every run takes them. No two have one name.</summary>
public sealed class EodSteps
{
    public EodSteps(IEnumerable<IEodStep> steps)
    {
        List = [.. steps];
    }

    public IReadOnlyList<IEodStep> List { get; }

    /// <summary>The names of the steps, in order.</summary>
    public IReadOnlyList<StepName> Names => [.. List.Select(step => step.Name)];
}
