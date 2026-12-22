using System.Buffers.Text;
using System.Text;
using MyBank.Channels.Domain;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R18: a cursor, written and read.</summary>
public class CursorTests
{
    private const string Start = "AQAAAAcAAAAAAAAAAA";
    private const string AfterTwo = "AQAAAAcAAAAAAAAAAjZjOWIxOWNiOTY3YjU2M2Q5ZDk2YjM0MWFkNGE4OWE3";
    private const string EntryId = "6c9b19cb967b563d9d96b341ad4a89a7";

    private static IEnumerable<TestCaseData> Written()
    {
        yield return new TestCaseData(Place.Start(7), Start).SetName("The start of feed 7");
        yield return new TestCaseData(Place.After(7, 2, EntryId), AfterTwo).SetName("After the second entry of feed 7");
    }

    [TestCaseSource(nameof(Written))]
    public void A_place_is_written_as_its_one_text_and_the_text_is_read_as_the_place(Place place, string text)
    {
        Assert.That(Cursor.Write(place), Is.EqualTo(text));
        Assert.That(Cursor.TryRead(text, out var read), Is.True);
        Assert.That(read, Is.EqualTo(place));
    }

    private static IEnumerable<TestCaseData> AtTheEdges()
    {
        yield return new TestCaseData(Place.Start(int.MaxValue), 18).SetName("The greatest feed id");
        yield return new TestCaseData(Place.After(1, long.MaxValue, EntryId), 60).SetName("The greatest sequence number");
        yield return new TestCaseData(Place.After(1, 1, "abcdefghijklmnopqrstuvwxyz-01234XYZ"), 64).SetName("An entry id of 35 characters with a hyphen");
        yield return new TestCaseData(Place.After(1, 1, "a"), 19).SetName("An entry id of one character");
    }

    [TestCaseSource(nameof(AtTheEdges))]
    public void A_place_at_an_edge_is_read_as_it_was_written(Place place, int length)
    {
        var text = Cursor.Write(place);

        Assert.That(text, Has.Length.EqualTo(length));
        Assert.That(Cursor.TryRead(text, out var read), Is.True);
        Assert.That(read, Is.EqualTo(place));
    }

    private static IEnumerable<TestCaseData> Unreadable()
    {
        yield return new TestCaseData("").SetName("An empty text");
        yield return new TestCaseData("abc").SetName("abc");
        yield return new TestCaseData(Start[..^1] + ".").SetName("A point");
        yield return new TestCaseData(Start[..^1] + "~").SetName("A tilde");
        yield return new TestCaseData(Start + "=").SetName("Padding");
        yield return new TestCaseData(Start + "==").SetName("Whole padding");
        yield return new TestCaseData(Start + " ").SetName("A space after it");
        yield return new TestCaseData(Text(form: 2, feed: 7, number: 0, id: "")).SetName("Another form");
        yield return new TestCaseData(Base64Url.EncodeToString(Bytes(1, 7, 0, "").AsSpan(0, 12))).SetName("12 bytes");
        yield return new TestCaseData(Text(1, 7, 2, new string('a', 36))).SetName("49 bytes");
        yield return new TestCaseData(Text(1, 7, 1, "")).SetName("13 bytes with the sequence number 1");
        yield return new TestCaseData(Text(1, 7, 0, "a")).SetName("14 bytes with the sequence number 0");
        yield return new TestCaseData(Text(1, 7, -1, "a")).SetName("A sequence number below 0");
        yield return new TestCaseData(Text(1, 7, -1, "")).SetName("A sequence number below 0 and no entry id");
        yield return new TestCaseData(Text(1, 7, 2, "abc def")).SetName("An entry id with a space");
        yield return new TestCaseData(Text(1, 7, 2, "abc\u00e9")).SetName("An entry id with a byte that is no letter");
        yield return new TestCaseData(Start[..^1] + "B").SetName("Bits that base 64 does not use");
        yield return new TestCaseData(new string('A', 200)).SetName("200 letters");
    }

    [TestCaseSource(nameof(Unreadable))]
    public void Another_text_cannot_be_read(string text)
    {
        Assert.That(Cursor.TryRead(text, out var place), Is.False);
        Assert.That(place, Is.Null);
    }

    [Test]
    public void A_place_has_a_number_exactly_when_it_has_an_entry_id()
    {
        Assert.That(Place.Start(7).IsStart, Is.True);
        Assert.That(Place.Start(7).SequenceNumber, Is.Zero);
        Assert.That(() => Place.After(7, 0, EntryId), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Place.After(7, -1, EntryId), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Place.After(7, 1, ""), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Place.After(7, 1, "a b"), Throws.InstanceOf<ArgumentException>());
    }

    private static string Text(byte form, int feed, long number, string id) => Base64Url.EncodeToString(Bytes(form, feed, number, id));

    private static byte[] Bytes(byte form, int feed, long number, string id)
    {
        var feedBytes = BitConverter.GetBytes(feed);
        var numberBytes = BitConverter.GetBytes(number);
        Array.Reverse(feedBytes);
        Array.Reverse(numberBytes);
        return [form, .. feedBytes, .. numberBytes, .. Encoding.Latin1.GetBytes(id)];
    }
}
