using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R17, R22 and R23: the customers and their identifiers.</summary>
public sealed class CustomerTests : ExtractFixture
{
    [Test]
    public async Task A_person_has_two_names_and_an_entity_one_and_a_closed_customer_is_there()
    {
        Fill().Other.ClosedOn = new DateOnly(2026, 12, 4);

        await IsMade();

        Assert.That(Lines("customers.jsonl"), Is.EqualTo(new[]
        {
            """{"externalId":"C000001","status":"clientStatusType.active","legalForm":"legalFormType.entity","firstname":null,"lastname":null,"fullname":"Demo One Limited","displayName":"Demo One Limited","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
            """{"externalId":"C000002","status":"clientStatusType.active","legalForm":"legalFormType.person","firstname":"Zoë","lastname":"O'Neil","fullname":null,"displayName":"Zoë O'Neil","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
            """{"externalId":"C000003","status":"clientStatusType.closed","legalForm":"legalFormType.person","firstname":"David","lastname":"White","fullname":null,"displayName":"David White","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":"2026-12-04"}""",
        }));
    }

    [Test]
    public async Task Every_identifier_comes_as_it_is_and_a_customer_with_none_has_no_record()
    {
        Fill().Entity.AddIdentifier("IRD number", "applied for C000123");

        await IsMade();

        Assert.That(Lines("identifiers.jsonl"), Is.EqualTo(new[]
        {
            """{"client":"C000001","documentType":"IRD number","documentKey":"applied for C000123","status":"clientIdentifierStatusType.active"}""",
            """{"client":"C000002","documentType":"IRD number","documentKey":"49-091-850","status":"clientIdentifierStatusType.active"}""",
            """{"client":"C000002","documentType":"Passport","documentKey":"LA\"123","status":"clientIdentifierStatusType.active"}""",
        }));
    }

    [Test]
    public async Task With_453_customers_the_list_is_asked_for_in_three_pages_and_each_is_a_record()
    {
        Fill();
        for (var n = 0; n < 450; n++)
        {
            Bank.AddPerson($"C{100_000 + n}", "Ana", "Kahu", SmallBank.Closed);
        }

        await IsMade();

        Assert.That(
            Bank.Requests.Where(request => request.Path == "/clients").Select(request => request.Parameter("offset")), Is.EqualTo(new[] { "0", "200", "400" }));
        Assert.That(Lines("customers.jsonl"), Has.Length.EqualTo(453).And.Unique);
    }

    [Test]
    public async Task A_customer_with_no_customer_number_and_two_with_one_number_refuse_the_extract()
    {
        Fill();
        Bank.AddPerson(null, "No", "Number", SmallBank.Closed, id: 71);
        Bank.AddPerson("C000003", "David", "White", SmallBank.Closed, id: 72);

        await IsRefused("customers with no externalId, by Fineract's id: 71", "customers with the one externalId C000003, by Fineract's id: 3, 72");
    }

    [Test]
    public async Task A_member_in_another_form_fails_as_unexpected_and_its_value_is_not_repeated()
    {
        Fill();
        Bank.AnswerNextWith(200, """{"totalFilteredRecords":1,"pageItems":[{"id":1,"externalId":{"value":"C000001"}}]}""", request => request.Path == "/clients");

        Assert.That(await Extract(), Is.EqualTo(1));
        Assert.That(Error.ToString(), Does.Contain("GET /clients").And.Contain("unexpected").And.Contain("pageItems[0].externalId").And.Not.Contain("C000001"));
        AssertNoFile();
    }
}
