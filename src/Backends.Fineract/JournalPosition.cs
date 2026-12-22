using System.Globalization;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Fineract;

/// <summary>
/// An intake position of this adapter (CH9 R20): a place in an account's journal, counted from 1, and the id of the
/// entry at that place. As text it is <c>1:65:2994</c>, where the first number is that of the form.
/// </summary>
internal sealed record JournalPosition(long Place, long EntryId)
{
    private const string Form = "1";

    /// <summary>
    /// Reads a position that intake gives back. One in another form was not written by this adapter: that is a fault and
    /// no answer of Fineract's, so it throws (CH2 R25).
    /// </summary>
    public static JournalPosition? Of(IntakePosition? position)
    {
        if (position is null)
        {
            return null;
        }

        var parts = position.Text.Split(':');
        return parts.Length == 3
            && parts[0] == Form
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var place)
            && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && place > 0
            && id > 0
                ? new JournalPosition(place, id)
                : throw new ArgumentException($"The Fineract adapter cannot read the intake position {position.Text}.", nameof(position));
    }

    public IntakePosition ToIntakePosition() =>
        IntakePosition.Of(string.Create(CultureInfo.InvariantCulture, $"{Form}:{Place}:{EntryId}"));
}
