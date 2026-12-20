namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R2: when a behaviour check is skipped, and why. These need no Fineract.</summary>
public sealed class BehaviourCheckSkipTests
{
    private static Func<string, string?> Environment(string? address, string? writes) => name => name switch
    {
        LiveChecks.Variable => address,
        BehaviourChecks.Writes => writes,
        _ => null,
    };

    [Test]
    public void Without_the_first_variable_a_check_is_skipped_with_a_reason_that_names_it()
    {
        var reason = BehaviourChecks.SkipReason(Environment(null, "yes"));

        Assert.That(reason, Is.EqualTo(LiveChecks.SkipReason));
        Assert.That(reason, Does.Contain("MYBANK_LEGACY_TEST_FINERACT "));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("no")]
    [TestCase("YES")]
    [TestCase("1")]
    public void With_the_first_and_without_the_second_holding_yes_a_check_is_skipped_with_a_reason_that_names_the_second_and_says_it_writes(string? writes)
    {
        var reason = BehaviourChecks.SkipReason(Environment("http://127.0.0.1:14480", writes));

        Assert.That(reason, Does.Contain("MYBANK_LEGACY_TEST_FINERACT_WRITES"));
        Assert.That(reason, Does.Contain("writes to Fineract"));
    }

    [Test]
    public void With_both_variables_a_check_runs()
    {
        Assert.That(BehaviourChecks.SkipReason(Environment("http://127.0.0.1:14480", "yes")), Is.Null);
    }
}
