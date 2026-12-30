namespace MyBank.Legacy.Tooling.Tests;

/// <summary>MG6 R40: which bank a live check meets. Logic alone, with no variable of the machine.</summary>
public sealed class LiveCheckBankTests
{
    private static Func<string, string?> Environment(string? address, string? bank, string? writes = null) => name => name switch
    {
        LiveChecks.Variable => address,
        LiveChecks.BankVariable => bank,
        BehaviourChecks.Writes => writes,
        _ => null,
    };

    private const string Address = "http://127.0.0.1:14480";

    [TestCase(null, LiveChecks.DefaultBank)]
    [TestCase("", LiveChecks.DefaultBank)]
    [TestCase("default", LiveChecks.DefaultBank)]
    [TestCase("migration", LiveChecks.MigrationBank)]
    public void A_live_check_runs_against_its_own_bank(string? held, string bank)
    {
        Assert.That(LiveChecks.Look(bank, Environment(Address, held)), Is.EqualTo(((string?)null, (string?)null)));
    }

    [TestCase(null, LiveChecks.MigrationBank)]
    [TestCase("default", LiveChecks.MigrationBank)]
    [TestCase("migration", LiveChecks.DefaultBank)]
    public void A_live_check_of_the_other_bank_is_skipped_with_a_reason_that_names_the_variable(string? held, string bank)
    {
        var (skipped, wrong) = LiveChecks.Look(bank, Environment(Address, held));

        Assert.That(skipped, Does.Contain("MYBANK_LEGACY_TEST_BANK").And.Contain(bank));
        Assert.That(wrong, Is.Null);
    }

    [TestCase(null)]
    [TestCase("migration")]
    public void A_live_check_that_names_no_bank_runs_against_both(string? held)
    {
        Assert.That(LiveChecks.Look(null, Environment(Address, held)), Is.EqualTo(((string?)null, (string?)null)));
    }

    [TestCase(null)]
    [TestCase(LiveChecks.DefaultBank)]
    [TestCase(LiveChecks.MigrationBank)]
    public void Any_other_value_fails_every_live_check(string? bank)
    {
        Assert.That(LiveChecks.Look(bank, Environment(Address, "other")).Wrong, Does.Contain("MYBANK_LEGACY_TEST_BANK").And.Contain("other"));
    }

    [Test]
    public void Without_an_address_every_live_check_is_skipped_whatever_the_bank()
    {
        Assert.That(LiveChecks.Look(LiveChecks.MigrationBank, Environment(null, "migration")).Skipped, Does.Contain("MYBANK_LEGACY_TEST_FINERACT "));
    }

    [Test]
    public void A_behaviour_check_is_skipped_against_the_migration_bank_though_it_may_write()
    {
        Assert.That(BehaviourChecks.SkipReason(Environment(Address, "migration", "yes")), Does.Contain("MYBANK_LEGACY_TEST_BANK"));
        Assert.That(BehaviourChecks.SkipReason(Environment(Address, null, "yes")), Is.Null);
    }
}
