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
        Assert.That(IntakeSettings.From(Configuration(null, null)), Is.EqualTo(new IntakeSettings(TimeSpan.FromMinutes(1), 4)));
        Assert.That(IntakeSettings.From(Configuration("00:00:05", "2")), Is.EqualTo(new IntakeSettings(TimeSpan.FromSeconds(5), 2)));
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

    private static IConfiguration Configuration(string? interval, string? runs)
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

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
