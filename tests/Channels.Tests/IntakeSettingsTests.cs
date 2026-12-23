using Microsoft.Extensions.Configuration;
using MyBank.Channels.Intake;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R50: the settings of intake, and the problems that name their variable.</summary>
public class IntakeSettingsTests
{
    [TestCase(null, null)]
    [TestCase("00:00:05", null)]
    [TestCase("01:00:00", null)]
    [TestCase(null, "1")]
    [TestCase(null, "32")]
    public void A_value_in_its_form_is_no_problem(string? interval, string? runs)
    {
        Assert.That(IntakeSettings.Check(Configuration(interval, runs)), Is.Empty);
    }

    [Test]
    public void With_no_value_the_interval_is_a_minute_and_four_runs_go_on_at_once()
    {
        Assert.That(IntakeSettings.From(Configuration(null, null)), Is.EqualTo(new IntakeSettings(TimeSpan.FromMinutes(1), 4, 5)));
        Assert.That(IntakeSettings.From(Configuration("00:00:05", "2")), Is.EqualTo(new IntakeSettings(TimeSpan.FromSeconds(5), 2, 5)));
    }

    [TestCase("1", 1)]
    [TestCase("366", 366)]
    public void The_limit_of_a_jump_is_a_number_of_days(string text, int days)
    {
        Assert.That(IntakeSettings.Check(Configuration(null, null, text)), Is.Empty);
        Assert.That(IntakeSettings.From(Configuration(null, null, text)).BusinessDateJumpLimit, Is.EqualTo(days));
    }

    [TestCase("0")]
    [TestCase("367")]
    [TestCase("five")]
    public void A_limit_of_a_jump_outside_its_form_is_a_problem_that_names_the_variable(string text)
    {
        Assert.That(IntakeSettings.Check(Configuration(null, null, text)), Has.Exactly(1).Contains("Channels__Intake__BusinessDateJumpLimit"));
    }

    [TestCase("00:00:00")]
    [TestCase("01:00:01")]
    [TestCase("soon")]
    public void An_interval_outside_its_form_is_a_problem_that_names_the_variable(string interval)
    {
        Assert.That(IntakeSettings.Check(Configuration(interval, null)), Has.Exactly(1).Contains("Channels__Intake__Interval"));
    }

    [TestCase("0")]
    [TestCase("33")]
    [TestCase("2.5")]
    public void A_number_of_runs_outside_its_form_is_a_problem_that_names_the_variable(string runs)
    {
        Assert.That(IntakeSettings.Check(Configuration(null, runs)), Has.Exactly(1).Contains("Channels__Intake__MaxConcurrentRuns"));
    }

    private static IConfiguration Configuration(string? interval, string? runs, string? jumpLimit = null)
    {
        var values = new Dictionary<string, string?>();
        if (interval is not null)
        {
            values[IntakeSettings.IntervalKey] = interval;
        }

        if (runs is not null)
        {
            values[IntakeSettings.MaxConcurrentRunsKey] = runs;
        }

        if (jumpLimit is not null)
        {
            values[IntakeSettings.BusinessDateJumpLimitKey] = jumpLimit;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
