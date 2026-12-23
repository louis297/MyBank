using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH10 R34 and R39: POST /operator/channels/confirmed-business-dates, with the table of Channels in the operator frame and a fresh database.</summary>
public class ConfirmBusinessDateRouteTests
{
    private const string Path = "/operator/channels/confirmed-business-dates";

    [Test]
    public async Task A_date_is_confirmed_under_the_name_of_the_credential_and_every_other_answer_is_told()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);
        await Take(database, 2026, 12, 8);

        Assert.That(await Post(program, "2027-01-01"), Is.EqualTo("""{"outcome":"notHeld"}"""));
        await Take(database, 2027, 1, 1);
        Assert.That(await Post(program, "2027-01-02"), Is.EqualTo("""{"outcome":"notHeld","heldBusinessDate":"2027-01-01"}"""));
        Assert.That(await Post(program, "2027-01-01"), Is.EqualTo("""{"outcome":"confirmed"}"""));
        Assert.That(await Post(program, "2027-01-01"), Is.EqualTo("""{"outcome":"alreadyAccepted"}"""));

        Assert.That(await AcceptedDates(database.Channels), Is.EqualTo(new[] { "2026-12-08 09:30", "2027-01-01 09:30 by ana" }));
    }

    [Test]
    public async Task Without_a_date_in_its_form_it_answers_400_and_without_a_credential_401()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await OperatorRouteProgram.Start(database.Channels);

        foreach (var json in new[] { """{"businessDate":"2027-1-1"}""", "{}" })
        {
            var (status, _, body) = await program.Post(Path, json);
            Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), body);
            using var error = JsonDocument.Parse(body);
            Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
            Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain("'businessDate'"));
        }

        program.Client.DefaultRequestHeaders.Authorization = null;
        using var content = new StringContent("""{"businessDate":"2027-01-01"}""", Encoding.UTF8, "application/json");
        using var response = await program.Client.PostAsync(Path, content);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private static async Task<string> Post(OperatorRouteProgram program, string date)
    {
        var (status, _, body) = await program.Post(Path, $"{{\"businessDate\": \"{date}\"}}");
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    private static async Task Take(TestDatabase database, int year, int month, int day)
    {
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        await new BusinessDateTaking(
                Contexts(database.Channels), IntakeSettings.Default, new FakeTimeProvider(Now), NullLogger<BusinessDateTaking>.Instance, services.GetRequiredService<IMeterFactory>())
            .Take(BusinessDate.Of(year, month, day), CancellationToken.None);
    }
}
