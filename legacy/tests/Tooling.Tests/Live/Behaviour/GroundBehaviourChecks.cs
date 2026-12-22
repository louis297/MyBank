using System.Text.Json;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R4, R5, R12: a check customer, a check account dated in the past, and the two check products.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class GroundBehaviourChecks : BehaviourChecks
{
    [Test]
    public async Task A_check_customer_and_a_check_account_dated_2026_11_01_are_created_with_the_external_ids_of_R4_and_the_account_is_active()
    {
        var account = await OpenAccount();

        var read = await Get(account.Path);
        var customer = await Get($"/clients/external-id/{account.CustomerExternalId}");
        var timeline = read.GetProperty("timeline");

        Assert.That(account.ExternalId, Does.Match("^CHK-A-[0-9a-f]{8}$"));
        Assert.That(account.CustomerExternalId, Does.Match("^CHK-C-[0-9a-f]{8}$"));
        Assert.That(read.GetProperty("status").GetProperty("id").GetInt32(), Is.EqualTo(300));
        Assert.That(
            new[] { "submittedOnDate", "approvedOnDate", "activatedOnDate" }.Select(name => Json.Date(timeline, name)),
            Is.EqualTo(new DateOnly?[] { November1, November1, November1 }));
        Assert.That(Json.Date(customer, "activationDate"), Is.EqualTo(November1));
        Assert.That(Json.Date(Json.Property(customer, "timeline"), "submittedOnDate"), Is.EqualTo(November1));
        Assert.That(Json.Long(customer, "id"), Is.EqualTo(account.ClientId));
    }

    [TestCase("K5NZ", "nominalAnnualInterestRate")]
    [TestCase("KMNZ", "currency.inMultiplesOf")]
    public async Task A_check_product_is_found_or_created_and_differs_from_SNZD_in_its_name_its_short_name_and_its_one_field_alone(string shortName, string field)
    {
        var id = await CheckProduct(shortName);

        var savings = await Get($"/savingsproducts/{Products["SNZD"]}");
        var check = await Get($"/savingsproducts/{id}");
        var differences = new List<string>();
        Differences(savings, check, string.Empty, differences);

        Assert.That(differences, Is.EquivalentTo(new[] { "id", "name", "shortName", field }));
    }

    /// <summary>The paths at which two JSON values differ, a field held by one and not the other included.</summary>
    private static void Differences(JsonElement? left, JsonElement? right, string path, List<string> found)
    {
        if (left is { ValueKind: JsonValueKind.Object } a && right is { ValueKind: JsonValueKind.Object } b)
        {
            var names = a.EnumerateObject().Select(field => field.Name).Union(b.EnumerateObject().Select(field => field.Name));
            foreach (var name in names)
            {
                Differences(
                    a.TryGetProperty(name, out var x) ? x : null,
                    b.TryGetProperty(name, out var y) ? y : null,
                    path.Length == 0 ? name : $"{path}.{name}",
                    found);
            }

            return;
        }

        if (left?.GetRawText() != right?.GetRawText())
        {
            found.Add(path);
        }
    }
}
