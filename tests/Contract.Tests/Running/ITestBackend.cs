namespace MyBank.Contract.Tests;

/// <summary>
/// The states that not every backend can be put into (MG1 R30). A test that needs one is made for the backends that have it: its fixture takes them from
/// <see cref="Backends"/>.
/// </summary>
[Flags]
public enum BackendStates
{
    None = 0,

    /// <summary>No read and no booking is answered (<see cref="ITestBackend.GoAway"/>).</summary>
    OutOfReach = 1,

    /// <summary>A booking is made, and its answer is lost (<see cref="ITestBackend.LoseTheNextAnswer"/>).</summary>
    AnswerLost = 2,

    /// <summary>An account takes debits and no credits (<see cref="BlockedBookings.Credits"/>).</summary>
    BlockedForCreditsAlone = 4,

    /// <summary>A movement counts from a date after the business date.</summary>
    LaterValueDate = 8,

    /// <summary>
    /// The business date is closing while the backend takes no booking (<see cref="ITestBackend.StopTakingBookings"/>): every read is answered, and the next date
    /// is open when it takes bookings again.
    /// </summary>
    DateIsClosing = 16,
}

/// <summary>The interest that the backend paid into an account, and the tax that it withheld from it. Both are above zero (MG1 R30).</summary>
public sealed record InterestAndTax(decimal Interest, decimal Tax);

/// <summary>An account that goes on in a second backend (CO2 R30): under the same account number, and with the balance that it brings.</summary>
public sealed record AccountThatGoesOn(string Number, string Currency, decimal Balance)
{
    /// <summary>The account as the backend has it now.</summary>
    public static async Task<AccountThatGoesOn> Of(ITestAccount account) => new(account.Number, account.Currency, await account.Balance());
}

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

    /// <summary>
    /// Tells it that bank-api of its bank is alive, before any test uses the bank, and again whenever bank-api was started anew (MG1 R29).
    /// </summary>
    /// <param name="operatorRoutes">A client of the operator listener, with the operator credential of the bank under test.</param>
    Task BankApiIsAlive(HttpClient operatorRoutes);

    /// <summary>The backend's business date.</summary>
    Task<DateOnly> BusinessDate();

    /// <summary>Moves the business date on, to a later one.</summary>
    Task SetBusinessDate(DateOnly date);

    /// <summary>A new account with no activity, under an account number that no other test has.</summary>
    /// <param name="currency">Its currency.</param>
    /// <param name="oldEnough">Whether a movement on it is to have the value date of any of the three days before the business date.</param>
    /// <param name="paysInterest">Whether <see cref="ITestAccount.PayInterest"/> is to be asked of it.</param>
    Task<ITestAccount> NewAccount(string currency = "NZD", bool oldEnough = false, bool paysInterest = false);

    /// <summary>
    /// Hook (MG1 R30): every booking that the bank asks for is answered "try again later", for every account, until <see cref="TakeBookingsAgain"/>.
    /// </summary>
    Task StopTakingBookings();

    Task TakeBookingsAgain();

    /// <summary>Hook, for <see cref="BackendStates.OutOfReach"/>: every read and every booking is unreachable, for every account, until <see cref="ComeBack"/>.</summary>
    Task GoAway();

    Task ComeBack();

    /// <summary>Hook (CH4 R52), for <see cref="BackendStates.AnswerLost"/>: the next booking that the bank asks for is made, and its answer is lost.</summary>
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
    /// the business date when none is given. An earlier one needs an account that is old enough, and a later one <see cref="BackendStates.LaterValueDate"/>.
    /// </summary>
    Task<BookedMovement> Credit(decimal amount, DateOnly? valueDate = null);

    /// <summary>The same, for money that leaves the account.</summary>
    Task<BookedMovement> Debit(decimal amount, DateOnly? valueDate = null);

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

    /// <summary>Closes the account, which holds nothing: the backend still has it, and takes no booking on it any more (CH10 R9).</summary>
    Task Close();

    /// <summary>Blocks the account, for one direction or for both, until <see cref="Unblock"/> (CH10 R9).</summary>
    Task Block(BlockedBookings bookings);

    Task Unblock();

    /// <summary>Hook: the account's balance differs from its activity by the amount, until <see cref="PutRight"/>.</summary>
    Task DifferBy(decimal amount);

    Task PutRight();
}
