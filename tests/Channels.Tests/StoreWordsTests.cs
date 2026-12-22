using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R5: the words of the store and their values. Another word is a fault, and is never taken for a known one.</summary>
public class StoreWordsTests
{
    [Test]
    public void Each_value_is_read_back_from_its_word()
    {
        Assert.That(Enum.GetValues<Direction>().Select(value => StoreWords.DirectionOf(StoreWords.Of(value))), Is.EqualTo(Enum.GetValues<Direction>()));
        Assert.That(Enum.GetValues<EntryOrigin>().Select(value => StoreWords.OriginOf(StoreWords.Of(value))), Is.EqualTo(Enum.GetValues<EntryOrigin>()));
        Assert.That(Enum.GetValues<MovementKind>().Select(value => StoreWords.KindOf(StoreWords.Of(value))), Is.EqualTo(Enum.GetValues<MovementKind>()));
    }

    [Test]
    public void Another_word_is_a_fault()
    {
        Assert.That(() => StoreWords.DirectionOf("Credit"), Throws.InvalidOperationException);
        Assert.That(() => StoreWords.OriginOf("correction"), Throws.InvalidOperationException);
        Assert.That(() => StoreWords.KindOf("fee"), Throws.InvalidOperationException);
    }
}
