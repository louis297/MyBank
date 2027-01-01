using MyBank.Core.Accounts.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Plans;
using MyBank.Primitives;

namespace MyBank.Migration.Tests;

/// <summary>MG8 R9 and R16: the folder of the plans of a parallel run, and the dates that a run may have.</summary>
public sealed class PlansReadingTests
{
    private static readonly BusinessDate AsAt = BusinessDate.Of(2026, 12, 5);

    private string _folder = null!;

    [SetUp]
    public void MakeAFolder() => _folder = Directory.CreateTempSubdirectory("mybank-plans-").FullName;

    [TearDown]
    public void RemoveIt() => Directory.Delete(_folder, recursive: true);

    /// <summary>Writes a plan for each date, with no step unless the test gives some.</summary>
    private void Write(BusinessDate first, BusinessDate last)
    {
        for (var date = first; date <= last; date = date.AddDays(1))
        {
            Write(date);
        }
    }

    private void Write(BusinessDate date, params string[] lines) => File.WriteAllText(Path.Combine(_folder, $"{date}.txt"), string.Concat(lines.Select(line => line + "\n")));

    private async Task<PlansOfARun> Read(BusinessDate? asAt = null)
    {
        PlansOfARun? plans = null;
        try
        {
            plans = await new PlansReading(NewZealandAccountNumberRule.OfTheNewCore).Read(_folder, asAt ?? AsAt, CancellationToken.None);
        }
        catch (NotImplementedException)
        {
            // Nothing is built yet: the assertion below says so.
        }

        Assert.That(plans, Is.Not.Null, "the plans are read");
        return plans!;
    }

    private async Task IsRefused(params string[] named)
    {
        var message = string.Empty;
        try
        {
            await Read();
        }
        catch (RunRefused refused)
        {
            message = refused.Message;
        }

        Assert.That(message, Does.StartWith("The plans are refused. "));
        foreach (var text in named)
        {
            Assert.That(message, Does.Contain(text));
        }
    }

    [Test]
    public async Task The_steps_of_every_date_are_read_in_their_order()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        Write(
            BusinessDate.Of(2026, 12, 7),
            "GEN-20261207-00001 deposit 99-0001-0000037-000 10.00 NZD",
            "GEN-20261207-00002 close 99-0001-0000045-000",
            "GEN-20261207-00003 tax-number C000001 applied for");
        Write(BusinessDate.Of(2026, 12, 6), "GEN-20261206-00001 post-interest 99-0001-0000037-000");

        var plans = await Read();

        Assert.That(
            (plans.Dates.First, plans.Dates.Last, plans.Dates.PaymentDate, plans.Dates.DaysBeforeThePayment),
            Is.EqualTo((BusinessDate.Of(2026, 12, 6), BusinessDate.Of(2027, 1, 4), BusinessDate.Of(2027, 1, 1), 26)));
        Assert.That(
            plans.Steps.Select(step => $"{step.Reference} {step.Kind}"),
            Is.EqualTo(new[] { "GEN-20261206-00001 PostInterest", "GEN-20261207-00001 Deposit", "GEN-20261207-00002 Close", "GEN-20261207-00003 TaxNumber" }));
        Assert.That(plans.Of(BusinessDate.Of(2026, 12, 7)), Has.Count.EqualTo(3));
        Assert.That(plans.Of(BusinessDate.Of(2026, 12, 8)), Is.Empty);
    }

    // ---- R9: the dates ----

    private static IEnumerable<TestCaseData<BusinessDate, BusinessDate, int>> Taken() =>
    [
        new(AsAt, BusinessDate.Of(2027, 1, 1), 26),
        new(AsAt, BusinessDate.Of(2027, 1, 31), 26),
        new(BusinessDate.Of(2026, 12, 31), BusinessDate.Of(2027, 1, 4), 0),
        new(BusinessDate.Of(2026, 12, 30), BusinessDate.Of(2027, 1, 2), 1),
    ];

    [TestCaseSource(nameof(Taken))]
    public async Task Dates_with_one_first_day_of_a_month_are_taken(BusinessDate asAt, BusinessDate last, int before)
    {
        Write(asAt.AddDays(1), last);

        var dates = (await Read(asAt)).Dates;

        Assert.That((dates.First, dates.Last, dates.PaymentDate, dates.DaysBeforeThePayment), Is.EqualTo((asAt.AddDays(1), last, BusinessDate.Of(2027, 1, 1), before)));
    }

    [Test]
    public async Task Dates_with_no_first_day_of_a_month_are_refused()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2026, 12, 20));

        await IsRefused("2026-12-06", "2026-12-20", "first day of a month");
    }

    [Test]
    public async Task Dates_with_two_first_days_of_a_month_are_refused()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 2, 1));

        await IsRefused("2026-12-06", "2027-02-01", "2027-01-01");
    }

    // ---- R16: the folder ----

    [Test]
    public async Task A_folder_that_is_not_there_is_refused()
    {
        _folder = Path.Combine(_folder, "none");
        try
        {
            await IsRefused("There is no folder");
        }
        finally
        {
            _folder = Path.GetDirectoryName(_folder)!;
        }
    }

    [Test]
    public async Task A_folder_with_no_file_is_refused() => await IsRefused("2026-12-06.txt");

    [Test]
    public async Task A_date_that_was_left_out_is_named()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        File.Delete(Path.Combine(_folder, "2026-12-19.txt"));

        await IsRefused("2026-12-19.txt");
    }

    [Test]
    public async Task Plans_that_do_not_begin_on_the_day_after_as_at_are_refused()
    {
        Write(AsAt.AddDays(2), BusinessDate.Of(2027, 1, 4));
        await IsRefused("2026-12-06.txt");

        Write(AsAt, AsAt.AddDays(1));
        await IsRefused("2026-12-05.txt");
    }

    [TestCase("notes.txt")]
    [TestCase("2026-12-06")]
    [TestCase("2026-13-06.txt")]
    public async Task A_file_with_another_name_is_refused(string name)
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        await File.WriteAllTextAsync(Path.Combine(_folder, name), string.Empty);

        await IsRefused(name);
    }

    [Test]
    public async Task A_folder_in_it_is_refused()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        Directory.CreateDirectory(Path.Combine(_folder, "2027-01-05.txt"));

        await IsRefused("2027-01-05.txt");
    }

    // ---- R16: the lines ----

    [TestCase("GEN-20261207-00002 transfer 99-0001-0000037-000", "line 2")]
    [TestCase("GEN-20261207-00003 close 99-0001-0000037-000", "line 2", TestName = "{m}(another number)")]
    [TestCase("GEN-20261208-00002 close 99-0001-0000037-000", "line 2", TestName = "{m}(another date)")]
    public async Task A_line_that_is_no_step_of_the_plan_is_named_by_its_number_and_its_text_is_not_written(string line, string named)
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        Write(BusinessDate.Of(2026, 12, 7), "GEN-20261207-00001 tax-number C000001 49091850", line);

        await IsRefused("2026-12-07.txt", named);

        Assert.That(async () => await Read(), Throws.TypeOf<RunRefused>().With.Message.Not.Contain("99-0001-0000037-000"));
    }

    [Test]
    public async Task A_file_whose_last_line_does_not_end_is_refused()
    {
        Write(AsAt.AddDays(1), BusinessDate.Of(2027, 1, 4));
        await File.WriteAllTextAsync(Path.Combine(_folder, "2026-12-07.txt"), "GEN-20261207-00001 close 99-0001-0000037-000");

        await IsRefused("2026-12-07.txt", "line 1");
    }
}
