using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R7 and R17 to R23: each canned response of a real Fineract is read into the records that its file holds.</summary>
public sealed class CannedRecordTests
{
    [Test]
    public void An_entity_and_a_person_of_the_list_of_customers() =>
        Assert.That(Page(Canned.Customers, "pageItems").Select(Records.Customer).Select(Text), Is.EqualTo(new[]
        {
            """{"externalId":"C000003","status":"clientStatusType.active","legalForm":"legalFormType.entity","firstname":null,"lastname":null,"fullname":"Demo Corporate 3 Limited","displayName":"Demo Corporate 3 Limited","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
            """{"externalId":"C000004","status":"clientStatusType.active","legalForm":"legalFormType.person","firstname":"Peter","lastname":"Scott","fullname":null,"displayName":"Peter Scott","activationDate":"2026-11-01","submittedOnDate":"2026-11-01","activatedOnDate":"2026-11-01","closedOnDate":null}""",
        }));

    [Test]
    public void The_identifiers_of_a_customer() =>
        Assert.That(Whole(Canned.Identifiers).Entries().Select(identifier => Records.Identifier("C000006", identifier)).Select(Text), Is.EqualTo(new[]
        {
            """{"client":"C000006","documentType":"IRD number","documentKey":"81492026","status":"clientIdentifierStatusType.active"}""",
        }));

    private static string Text(JsonLine line) => line.ToString();

    private static Member Whole(string canned) => new(Canned.Request(canned), string.Empty, Canned.Element(canned));

    private static IReadOnlyList<Member> Page(string canned, string entries) => Whole(canned)[entries].Entries();
}
