namespace MyBank.Payments.Domain;

/// <summary>
/// The round in which bank-worker takes up the work that waits for the backend (CH11 R7 to R9). A tick takes a limited number, and
/// goes on where the one before it ended: at its place, which is the piece of work that was taken up last. So work that never
/// comes to an end keeps none that comes after it from being taken up.
/// </summary>
public static class Round
{
    /// <summary>
    /// What a tick takes up: the work that stands after the place, and then that from the start of the order, up to so many in all
    /// and none twice.
    /// </summary>
    /// <param name="after">The work that stands after the place, in its order. With no place, all of it does.</param>
    /// <param name="upToThePlace">The work from the start of the order up to the place, the place included, in its order.</param>
    /// <param name="most">How many a tick takes up at most.</param>
    public static IReadOnlyList<T> Of<T>(IEnumerable<T> after, IEnumerable<T> upToThePlace, int most) => [.. after.Concat(upToThePlace).Distinct().Take(most)];
}
