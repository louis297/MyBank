using MyBank.Primitives;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R5: the settlement accounts, and the problems of the settings that name them.</summary>
public sealed class NewCoreSettingsTests
{
    private const string Key = "NewCore:SettlementAccounts";

    /// <summary>A configuration with these settings below the key, and nothing below any other.</summary>
    private static Func<string, IEnumerable<KeyValuePair<string, string?>>> With(params (string Currency, string? Account)[] settings) =>
        key => key == Key ? settings.Select(its => KeyValuePair.Create(its.Currency, its.Account)) : throw new AssertionException($"The settings below {key} were asked for.");

    [Test]
    public void Each_currency_that_is_named_has_its_settlement_account_and_another_has_none()
    {
        var settings = NewCoreSettings.From(With(("NZD", "1010-NZD"), ("USD", "1010-USD")));

        Assert.That(settings.SettlementAccountOf(Currency.FromCode("NZD"))?.Value, Is.EqualTo("1010-NZD"));
        Assert.That(settings.SettlementAccountOf(Currency.FromCode("USD"))?.Value, Is.EqualTo("1010-USD"));
        Assert.That(settings.SettlementAccountOf(Currency.FromCode("JPY")), Is.Null);
        Assert.That(settings.ToLogText(), Is.EqualTo("1010-NZD for NZD, 1010-USD for USD"));
    }

    [Test]
    public void One_currency_is_enough() => Assert.That(NewCoreSettings.Check(With(("USD", "S-1"))), Is.Empty);

    [TestCase("XXX")]
    [TestCase("nzd")]
    [TestCase("")]
    public void A_key_that_is_no_currency_of_the_bank_is_a_problem_that_names_its_variable(string currency) =>
        AssertProblems([(currency, "1010-NZD")], $"NewCore__SettlementAccounts__{currency}");

    [TestCase(null)]
    [TestCase("")]
    [TestCase("1010 NZD")]
    [TestCase("1010-nzd")]
    [TestCase("123456789012345678901")]
    public void A_value_that_is_no_GL_account_number_is_a_problem_that_names_its_variable(string? account) =>
        AssertProblems([("NZD", account)], "NewCore__SettlementAccounts__NZD");

    [Test]
    public void No_settlement_account_at_all_is_a_problem() => AssertProblems([], "NewCore__SettlementAccounts");

    [Test]
    public void Two_settings_that_are_wrong_are_two_problems_beside_one_that_is_right() =>
        AssertProblems([("NZD", "1010-NZD"), ("XXX", "1010-NZD"), ("USD", "?")], "NewCore__SettlementAccounts__XXX", "NewCore__SettlementAccounts__USD");

    /// <summary>One problem for each variable, in their order, and settings that are not made.</summary>
    private static void AssertProblems((string, string?)[] settings, params string[] variables)
    {
        var problems = NewCoreSettings.Check(With(settings));

        Assert.That(problems.Select(problem => problem[..problem.IndexOf(':', StringComparison.Ordinal)]), Is.EqualTo(variables));
        Assert.That(() => NewCoreSettings.From(With(settings)), Throws.InvalidOperationException.With.Message.EqualTo(problems[0]));
    }
}
