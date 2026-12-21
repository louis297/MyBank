using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Port.Tests;

/// <summary>CH2 R19: a source reference is a backend's name and the backend's own id, matched exactly.</summary>
public class SourceReferenceTests
{
    [TestCase("fineract", "1234")]
    [TestCase("fineract", "S:1234-a.b_c")]
    [TestCase("newcore2", "A")]
    public void A_name_and_an_id_in_their_forms_make_one(string backend, string id)
    {
        var reference = SourceReference.Of(backend, id);

        Assert.That(reference.Backend, Is.EqualTo(backend));
        Assert.That(reference.Id, Is.EqualTo(id));
    }

    private static IEnumerable<TestCaseData> Refused()
    {
        yield return new TestCaseData("Fineract", "1234").SetName("A backend's name with a capital");
        yield return new TestCaseData("", "1234").SetName("An empty backend's name");
        yield return new TestCaseData(null, "1234").SetName("No backend's name");
        yield return new TestCaseData(new string('a', 21), "1234").SetName("A backend's name of 21 characters");
        yield return new TestCaseData("fineract", "").SetName("An empty id");
        yield return new TestCaseData("fineract", null).SetName("No id");
        yield return new TestCaseData("fineract", new string('1', 101)).SetName("An id of 101 characters");
        yield return new TestCaseData("fineract", "12 34").SetName("An id with a space");
        yield return new TestCaseData("fineract", "12/34").SetName("An id with a slash");
    }

    [TestCaseSource(nameof(Refused))]
    public void Another_form_makes_none(string? backend, string? id)
    {
        Assert.That(SourceReference.TryOf(backend, id, out var reference), Is.False);
        Assert.That(reference, Is.Null);
        Assert.That(() => SourceReference.Of(backend, id), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void The_longest_forms_are_made()
    {
        Assert.That(SourceReference.Of(new string('a', 20), new string('1', 100)).Id, Has.Length.EqualTo(100));
    }

    [Test]
    public void Two_are_equal_when_both_parts_are()
    {
        Assert.That(SourceReference.Of("fineract", "a"), Is.EqualTo(SourceReference.Of(string.Concat("fine", "ract"), "a")));
        Assert.That(SourceReference.Of("fineract", "a"), Is.Not.EqualTo(SourceReference.Of("fineract", "A")));
        Assert.That(SourceReference.Of("fineract", "a"), Is.Not.EqualTo(SourceReference.Of("newcore", "a")));
    }
}
