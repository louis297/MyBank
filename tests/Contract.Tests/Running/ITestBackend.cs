namespace MyBank.Contract.Tests;

/// <summary>What sort of movement a test books: the words of the contract.</summary>
public enum MovementSort
{
    Ordinary,
    Interest,
    Tax,
}

/// <summary>The interest that the backend paid into an account, and the tax that it withheld from it. Both are above zero (MG1 R30).</summary>
public sealed record InterestAndTax(decimal Interest, decimal Tax);

/// <summary>The handle of a movement that a test booked, to undo it by.</summary>
public sealed record BookedMovement(string Handle);

/// <summary>
/// The test backend (CH3 R30): what a contract test asks of a backend, in the bank's words and in none of a backend's.
/// Each backend that exists has one implementation.
/// </summary>
public interface ITestBackend : IAsyncDisposable
{
    /// <summary>The environment variables that make a host use this backend.</summary>
    IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>The backend's business date.</summary>
    DateOnly BusinessDate { get; }

    Task SetBusinessDate(DateOnly date);

    /// <summary>A new account with no activity, under an account number that no other test has.</summary>
    Task<ITestAccount> NewAccount(string currency = "NZD");

    /// <summary>
    /// Hook (MG1 R30): every booking that the bank asks for is answered "try again later", for every account, until <see cref="TakeBookingsAgain"/>.
    /// </summary>
    Task StopTakingBookings();

    Task TakeBookingsAgain();

    /// <summary>Hook: every read and every booking is unreachable, for every account, until <see cref="ComeBack"/>.</summary>
    Task GoAway();

    Task ComeBack();

    /// <summary>Hook (CH4 R52): the next booking that the bank asks for is made, and its answer is lost.</summary>
    Task LoseTheNextAnswer();
}

/// <summary>The bookings that a block keeps off an account (CH10 R9).</summary>
public enum BlockedBookings
{
    Debits,
    Credits,
    Both,
}

/// <summary>An account of the test backend.</summary>
public interface ITestAccount
{
    string Number { get; }

    string Currency { get; }

    /// <summary>
    /// One more movement at the end of the account's activity, booked on the backend's business date. The value date is
    /// the business date when none is given.
    /// </summary>
    Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate = null, MovementSort sort = MovementSort.Ordinary);

    /// <summary>The same, for money that leaves the account.</summary>
    Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate = null, MovementSort sort = MovementSort.Ordinary);

    /// <summary>
    /// Two more movements at the end of the activity: interest that the backend pays the account, and the tax that it withholds from it. The backend says the
    /// amounts, and its business date may be a later one afterwards (MG1 R30).
    /// </summary>
    Task<InterestAndTax> PayInterest();

    /// <summary>One more item at the end of the activity: the undoing of the movement.</summary>
    Task Undo(BookedMovement movement);

    /// <summary>How many movements the backend holds for the account that the bank asked for (CH4 R52).</summary>
    Task<int> MovementsAskedFor();

    /// <summary>The balance that the backend gives for the account.</summary>
    Task<decimal> Balance();

    /// <summary>Closes the account: the backend still has it, and takes no booking on it any more (CH10 R9).</summary>
    Task Close();

    /// <summary>Blocks the account, for one direction or for both, until <see cref="Unblock"/> (CH10 R9).</summary>
    Task Block(BlockedBookings bookings);

    Task Unblock();

    /// <summary>Hook: the account's balance differs from its activity by the amount, until <see cref="PutRight"/>.</summary>
    Task DifferBy(decimal amount);

    Task PutRight();
}
