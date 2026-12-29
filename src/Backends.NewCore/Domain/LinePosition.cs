using System.Globalization;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.NewCore.Domain;

/// <summary>
/// An intake position of this adapter (MG1 R15): the line number of the last line that intake was given. As text it is <c>1:57</c>, where the first number
/// is that of the form. One can be made for any line of an account without a read of the core.
/// </summary>
internal sealed record LinePosition(long LineNumber)
{
    private const string Form = "1";

    /// <summary>
    /// Reads a position that intake gives back. One in another form was not written by this adapter: that is a fault and no answer of the core's, so it
    /// throws (CH2 R25).
    /// </summary>
    public static LinePosition? Of(IntakePosition? position)
    {
        if (position is null)
        {
            return null;
        }

        var parts = position.Text.Split(':');
        return parts.Length == 2
            && parts[0] == Form
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number > 0
                ? new LinePosition(number)
                : throw new ArgumentException($"The new-core adapter cannot read the intake position {position.Text}.", nameof(position));
    }

    public IntakePosition ToIntakePosition() => IntakePosition.Of(string.Create(CultureInfo.InvariantCulture, $"{Form}:{LineNumber}"));
}
