using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Store;

/// <summary>One row of <c>channels.Feed</c>: one feed (CH2 R27), the only row of the store that changes.</summary>
public sealed class FeedRecord
{
    private decimal _lastStatementBalance;

    public int FeedId { get; set; }

    public required string AccountNumber { get; set; }

    public required Currency Currency { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public required string StartedBy { get; set; }

    public string? IntakePosition { get; set; }

    public long LastSequenceNumber { get; set; }

    public Money LastStatementBalance
    {
        get => Money.Of(_lastStatementBalance, Currency);
        set => _lastStatementBalance = Columns.AmountOf(value, Currency);
    }

    public long ServingLimit { get; set; }

    public DateTimeOffset? StoppedSince { get; set; }

    public string? StopReason { get; set; }

    public string? StopItemBackend { get; set; }

    public string? StopItemId { get; set; }

    /// <summary>The system time of the feed's last backend balance check that agreed (CH3 R26). Null until one has.</summary>
    public DateTimeOffset? LastAgreedCheckAt { get; set; }

    /// <summary>The first business date that has not ended for the feed (CH8 R11). Null until a check that agreed gave it one.</summary>
    public BusinessDate? NextStatementDate { get; set; }
}

/// <summary>One row of <c>channels.StatementEntry</c>: one statement entry (CH2 R29), never changed.</summary>
public sealed class StatementEntryRecord
{
    private decimal _amount;
    private decimal _statementBalance;

    public int FeedId { get; set; }

    public long SequenceNumber { get; set; }

    public required string EntryId { get; set; }

    public required string MadeFrom { get; set; }

    public required string Direction { get; set; }

    public required Currency Currency { get; set; }

    public Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    public Money StatementBalance
    {
        get => Money.Of(_statementBalance, Currency);
        set => _statementBalance = Columns.AmountOf(value, Currency);
    }

    public BusinessDate BookingDate { get; set; }

    public BusinessDate ValueDate { get; set; }

    public required string Kind { get; set; }

    public required string SourceBackend { get; set; }

    public required string SourceId { get; set; }

    public string? ReturnOf { get; set; }

    public DateTimeOffset AppendedAt { get; set; }

    /// <summary>The booking reference the movement carried (CH4 R29 and R44). With none, the four that follow are null too.</summary>
    public string? BookingReference { get; set; }

    public string? EndToEndId { get; set; }

    public string? CounterpartyName { get; set; }

    public string? CounterpartyAccount { get; set; }

    public string? Reference { get; set; }

    /// <summary>Why a payment came back (CH5 R28), on the entry of the credit that sent it back.</summary>
    public string? ReturnReason { get; set; }
}

/// <summary>One row of <c>channels.BackendBalanceCheck</c>: the result of one backend balance check (CH2 R42).</summary>
public sealed class BackendBalanceCheckRecord
{
    private decimal _statementBalance;
    private decimal _backendBalance;

    public long CheckId { get; set; }

    public int FeedId { get; set; }

    public long SequenceNumber { get; set; }

    public required Currency Currency { get; set; }

    public Money StatementBalance
    {
        get => Money.Of(_statementBalance, Currency);
        set => _statementBalance = Columns.AmountOf(value, Currency);
    }

    public Money BackendBalance
    {
        get => Money.Of(_backendBalance, Currency);
        set => _backendBalance = Columns.AmountOf(value, Currency);
    }

    public DateTimeOffset CheckedAt { get; set; }

    /// <summary>The business date that the backend gave before the run of the check read any activity (CH8 R13), or null when it gave none.</summary>
    public BusinessDate? BusinessDate { get; set; }
}

/// <summary>One row of <c>channels.StatementDay</c>: one business date that has ended for one feed (CH8 R9), never changed.</summary>
public sealed class StatementDayRecord
{
    private decimal _openingBalance;
    private decimal _closingBalance;

    public int FeedId { get; set; }

    public BusinessDate StatementDate { get; set; }

    public required string StatementId { get; set; }

    /// <summary>The date's entries have sequence numbers above this one.</summary>
    public long AfterSequenceNumber { get; set; }

    /// <summary>The sequence number of the date's last entry, or the one above when it has none.</summary>
    public long LastSequenceNumber { get; set; }

    public required Currency Currency { get; set; }

    public Money OpeningBalance
    {
        get => Money.Of(_openingBalance, Currency);
        set => _openingBalance = Columns.AmountOf(value, Currency);
    }

    public Money ClosingBalance
    {
        get => Money.Of(_closingBalance, Currency);
        set => _closingBalance = Columns.AmountOf(value, Currency);
    }

    /// <summary>The system time of the check that ended the date.</summary>
    public DateTimeOffset EndedAt { get; set; }
}

/// <summary>One row of <c>channels.CorporateCustomer</c>: one corporate customer (CH3 R7), never changed.</summary>
public sealed class CorporateCustomerRecord
{
    public required string CorporateCustomerId { get; set; }

    public DateTimeOffset MadeAt { get; set; }

    public required string MadeBy { get; set; }
}

/// <summary>One row of <c>channels.CorporateCustomerAccount</c>: a feed given to a corporate customer (CH3 R8), never changed.</summary>
public sealed class CorporateCustomerAccountRecord
{
    public int FeedId { get; set; }

    public required string CorporateCustomerId { get; set; }

    public DateTimeOffset GivenAt { get; set; }

    public required string GivenBy { get; set; }
}

/// <summary>
/// One row of <c>channels.Credential</c>: one credential that the bank issued (CH7 R6), never removed. It changes once,
/// when it is withdrawn.
/// </summary>
public sealed class CredentialRecord
{
    public required string CredentialId { get; set; }

    public required string CorporateCustomerId { get; set; }

    /// <summary>1 or 2: a corporate customer has at most one live credential in each (R9).</summary>
    public byte Slot { get; set; }

    /// <summary>The SHA-256 of the secret. The bank keeps no secret (R8).</summary>
    public required byte[] SecretHash { get; set; }

    public required string RequestId { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public required string IssuedBy { get; set; }

    /// <summary>Null while the credential is live.</summary>
    public DateTimeOffset? WithdrawnAt { get; set; }

    public string? WithdrawnBy { get; set; }
}
