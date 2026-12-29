using MyBank.Backends.NewCore.Domain;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.BusinessDates;
using AccountNumber = MyBank.Backends.Port.Domain.AccountNumber;

namespace MyBank.Backends.NewCore;

/// <summary>
/// The new-core adapter (MG1): the backend port over the public interface of Core.Accounts and Core.Ledger, in the process of the core. It remembers nothing
/// from one call to the next (R1).
/// </summary>
public sealed class NewCoreBackend : IBackendActivity, IBackendBusinessDate, IBackendBooking
{
    /// <summary>The name of this backend, in the configuration and in every source reference (R4).</summary>
    public const string BackendName = LineItem.Backend;

    private readonly ActivityReading _activity;
    private readonly BusinessDateReading _businessDates;
    private readonly Booking _booking;

    /// <param name="lines">The core's read of the lines of an account with its balance.</param>
    /// <param name="accounts">The core's read of an account.</param>
    /// <param name="postings">The core's postings to an account.</param>
    /// <param name="rule">The account number rule that the core is composed with.</param>
    /// <param name="businessDates">The ledger's read of the business date.</param>
    /// <param name="settings">The settlement accounts.</param>
    /// <param name="error">Writes a line to the host's log at level Error: what a person has to look at (R26).</param>
    public NewCoreBackend(
        AccountLinesReading lines,
        AccountReading accounts,
        AccountPostings postings,
        IAccountNumberRule rule,
        BusinessDateReading businessDates,
        NewCoreSettings settings,
        Action<string> error)
    {
        ArgumentNullException.ThrowIfNull(businessDates);
        _activity = new ActivityReading(lines, rule, error);
        _businessDates = businessDates;
        _booking = new Booking(postings, accounts, rule, settings, error);
    }

    public string Name => BackendName;

    /// <summary>The posting lines of the account after the position, or from its first, as a page of the port (R8 to R19).</summary>
    public Task<ActivityAnswer> ActivityAfter(AccountNumber account, IntakePosition? position, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        var after = LinePosition.Of(position);
        return StoreFailure.Answered(() => _activity.After(account, after, cancellationToken), reason => new ActivityAnswer.Unreachable(reason), cancellationToken);
    }

    /// <summary>The business date of the core, whatever its state (R20): while a date is closing it is still that date.</summary>
    public Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken) => StoreFailure.Answered<BusinessDateAnswer>(
        async () => (await _businessDates.Picture(cancellationToken)).Current is { } current
            ? new BusinessDateAnswer.Found(current.Date)
            : new BusinessDateAnswer.Unreachable("The new core has no business date"),
        reason => new BusinessDateAnswer.Unreachable(reason),
        cancellationToken);

    /// <summary>One credit or one debit of an account, against the settlement account of its currency, once for its booking reference (R22 to R26).</summary>
    public Task<BookingAnswer> Book(BookingRequest booking, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        return StoreFailure.Answered(() => _booking.Make(booking, cancellationToken), reason => new BookingAnswer.TryAgainLater(reason), cancellationToken);
    }
}
