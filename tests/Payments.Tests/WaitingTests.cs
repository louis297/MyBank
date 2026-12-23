using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Tests.Support;
using MyBank.Payments.Waiting;

namespace MyBank.Payments.Tests;

/// <summary>CH7 R30 to R32: waiting work, and the health check payments:waiting, over a store of the test's own.</summary>
public sealed class WaitingTests : GoingBackFixture
{
    private const string Nothing = "instructions=0 recalls=0 clearingBookings=0";

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task With_nothing_that_waits_every_number_is_0_and_there_is_no_time()
    {
        Assert.That(await Check(), Is.EqualTo((HealthStatus.Healthy, Nothing)));
    }

    [Test]
    public async Task An_instruction_is_counted_once_it_has_waited_longer_than_the_limit()
    {
        Backend.Answer = OutOfReach;
        await Take(Instruction());

        Time.Advance(TimeSpan.FromMinutes(4));
        Assert.That(await Check(), Is.EqualTo((HealthStatus.Healthy, Nothing)));
        Time.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Check(), Is.EqualTo((HealthStatus.Healthy, Nothing)), "exactly the limit is not longer than it");

        Time.Advance(TimeSpan.FromSeconds(1));
        Assert.That(await Check(), Is.EqualTo((HealthStatus.Degraded, "instructions=1 recalls=0 clearingBookings=0 waitingSinceDateTime=2026-12-22T09:30:00Z")));
        Assert.That(await Check("00:05:01"), Is.EqualTo((HealthStatus.Healthy, Nothing)), "the limit is the configuration's");
    }

    [Test]
    public async Task A_return_instruction_counts_as_one_instruction_and_not_as_a_recall()
    {
        var inward = await Arrives();
        Backend.Answer = OutOfReach;
        await SendBack(ReturnFor(inward), inward);

        Time.Advance(TimeSpan.FromMinutes(6));

        Assert.That(await Check(), Is.EqualTo((HealthStatus.Degraded, "instructions=1 recalls=0 clearingBookings=0 waitingSinceDateTime=2026-12-22T09:30:00Z")));
    }

    [Test]
    public async Task A_recall_is_counted_while_the_backend_has_not_answered_for_its_debit()
    {
        var (asking, booked, refused) = (await Arrives(), await Arrives(), await Arrives());
        await Recall(NewRequest(), booked.Id);
        Backend.Answer = Refused;
        await Recall(NewRequest(), refused.Id);
        Backend.Answer = OutOfReach;
        await Recall(NewRequest(), asking.Id);

        Time.Advance(TimeSpan.FromMinutes(6));

        Assert.That(await Check(), Is.EqualTo((HealthStatus.Degraded, "instructions=0 recalls=1 clearingBookings=0 waitingSinceDateTime=2026-12-22T09:30:00Z")));
    }

    [Test]
    public async Task A_clearing_booking_is_counted_while_it_settles_and_never_while_it_waits_for_a_window()
    {
        await Injected();
        Time.Advance(TimeSpan.FromDays(1));
        Assert.That(await Check(), Is.EqualTo((HealthStatus.Healthy, Nothing)));

        await AskForWindow();
        Backend.Answer = OutOfReach;
        await OneTick().Run(CancellationToken.None);
        Time.Advance(TimeSpan.FromMinutes(6));

        Assert.That(await Check(), Is.EqualTo((HealthStatus.Degraded, "instructions=0 recalls=0 clearingBookings=1 waitingSinceDateTime=2026-12-23T09:30:00Z")));
    }

    [Test]
    public async Task A_credit_that_the_backend_refused_is_no_waiting_work()
    {
        await Injected();
        await AskForWindow();
        Backend.Answer = OutOfReach;
        await OneTick().Run(CancellationToken.None);
        Time.Advance(TimeSpan.FromMinutes(6));
        Assert.That((await Check()).Status, Is.EqualTo(HealthStatus.Degraded));

        Backend.Answer = new BookingAnswer.Refused(RefusalReason.AccountClosed);
        await OneTick().Run(CancellationToken.None);

        Assert.That(await Check(), Is.EqualTo((HealthStatus.Healthy, Nothing)));
    }

    [Test]
    public async Task Of_one_of_each_kind_the_time_is_that_of_the_oldest_and_what_has_its_answer_is_not_counted()
    {
        await Take(Instruction());
        Backend.Answer = Refused;
        await Take(Instruction());
        await Injected();
        var recalled = await Arrives();
        Backend.Answer = OutOfReach;
        await AskForWindow();
        await OneTick().Run(CancellationToken.None);
        Time.Advance(TimeSpan.FromMinutes(1));
        await Recall(NewRequest(), recalled.Id);
        Time.Advance(TimeSpan.FromMinutes(1));
        await Take(Instruction());

        Time.Advance(TimeSpan.FromMinutes(6));

        Assert.That(await Check(), Is.EqualTo((HealthStatus.Degraded, "instructions=1 recalls=1 clearingBookings=1 waitingSinceDateTime=2026-12-22T09:30:00Z")));
    }

    [Test]
    public async Task With_a_store_that_does_not_answer_the_check_is_unhealthy()
    {
        var (status, _) = await Check(store: "Server=127.0.0.1,1;Database=Nowhere;User ID=nobody;Password=NotARealPassword1;Connect Timeout=1;TrustServerCertificate=True");

        Assert.That(status, Is.EqualTo(HealthStatus.Unhealthy));
    }

    [TestCase(null, 300)]
    [TestCase("00:00:01", 1)]
    [TestCase("1.00:00:00", 86400)]
    public void The_limit_is_from_1_second_to_1_day_and_five_minutes_when_there_is_none(string? limit, int seconds)
    {
        Assert.That(WaitingSettings.Check(Configuration(limit)), Is.Empty);
        Assert.That(WaitingSettings.From(Configuration(limit)).Limit, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [TestCase("00:00:00")]
    [TestCase("1.00:00:01")]
    [TestCase("soon")]
    [TestCase("")]
    public void A_limit_outside_its_form_is_a_problem_that_names_the_variable(string limit) =>
        Assert.That(WaitingSettings.Check(Configuration(limit)), Has.Exactly(1).Contains("Payments__Waiting__Limit"));

    private static IConfiguration Configuration(string? limit, string store = "") => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Payments:Waiting:Limit"] = limit, ["ConnectionStrings:Payments"] = store })
        .Build();

    /// <summary>What the check says over the store: its status, and its fields in their order.</summary>
    private async Task<(HealthStatus Status, string Fields)> Check(string? limit = null, string? store = null)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<TimeProvider>(Time);
        services.AddHealthChecks();
        services.AddPayments(Configuration(limit, store ?? Store), backend: null);
        await using var provider = services.BuildServiceProvider();
        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        Assert.That(report.Entries.Keys, Is.EqualTo(new[] { "payments:waiting" }));
        var entry = report.Entries["payments:waiting"];
        return (entry.Status, string.Join(' ', entry.Data.Select(field => $"{field.Key}={field.Value}")));
    }
}
