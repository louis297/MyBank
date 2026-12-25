using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R10, R11, R13 and R14: the name and the count of a step, the step list, and where a run goes on.</summary>
public sealed class StepTests
{
    private static readonly StepName[] List = [StepName.Of("one"), StepName.Of("two"), StepName.Of("three")];

    [TestCase("proveBooks")]
    [TestCase("a")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHI")]
    public void A_step_name_is_1_to_35_letters_of_which_the_first_is_small(string text)
    {
        Assert.That(StepName.TryOf(text, out var name), Is.True);
        Assert.That((name!.Value, name.ToString()), Is.EqualTo((text, text)));
        Assert.That(StepName.Of(text), Is.EqualTo(name));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ProveBooks")]
    [TestCase("prove-books")]
    [TestCase("prove books")]
    [TestCase("step1")]
    [TestCase("\u00e9tape")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHIJ")]
    public void Any_other_text_is_no_step_name(string? text)
    {
        Assert.That(StepName.TryOf(text, out var name), Is.False);
        Assert.That(name, Is.Null);
        Assert.That(() => StepName.Of(text!), Throws.ArgumentException);
    }

    [Test]
    public void A_count_is_zero_or_above()
    {
        Assert.That(new[] { StepCount.Of(0).Value, StepCount.Of(366).Value }, Is.EqualTo(new[] { 0L, 366L }));
        Assert.That(() => StepCount.Of(-1), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void A_run_goes_on_at_the_first_step_of_the_list_that_has_not_ended()
    {
        Assert.That(Next(), Is.EqualTo(List[0]));
        Assert.That(Next("one"), Is.EqualTo(List[1]));
        Assert.That(Next("one", "three"), Is.EqualTo(List[1]));
        Assert.That(Next("two", "another"), Is.EqualTo(List[0]));
        Assert.That(Next("one", "two", "three"), Is.Null, "only the finish is left");
        Assert.That(StepOrder.Next([], new HashSet<StepName>()), Is.Null, "a list with no step");

        static StepName? Next(params string[] ended) => StepOrder.Next(List, ended.Select(StepName.Of).ToHashSet());
    }

    [Test]
    public void A_list_keeps_its_order_and_has_no_name_twice()
    {
        Assert.That(new EodSteps([new CountingStep("one"), new CountingStep("two")]).Names.Select(name => name.Value), Is.EqualTo(new[] { "one", "two" }));
        Assert.That(() => new EodSteps([new CountingStep("one"), new CountingStep("two"), new CountingStep("one")]), Throws.ArgumentException);
    }
}
