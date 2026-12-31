using MyBank.Core.Accounts.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Store;

/// <summary>One of the two rows of <c>core.NumberSeries</c> (CL2 R3): how many serials of a series have been taken. No code adds one or removes one.</summary>
public sealed class NumberSeriesRecord
{
    public required NumberSeries Series { get; set; }

    /// <summary>The count. It only grows, under an update lock on the row.</summary>
    public required int Taken { get; set; }
}

/// <summary>One row of <c>core.Customer</c> (CL2 R5). Never changed, its name included.</summary>
public sealed class CustomerRecord
{
    public required string CustomerNumber { get; set; }

    public required CustomerKind CustomerKind { get; set; }

    public required string Name { get; set; }

    /// <summary>The business date on which it was opened.</summary>
    public required BusinessDate OpenedOn { get; set; }

    public required string OpenedBy { get; set; }

    public required DateTimeOffset OpenedAt { get; set; }

    /// <summary>The request id of its opening.</summary>
    public required string RequestId { get; set; }

    /// <summary>What was said of it when it was opened.</summary>
    public CustomerContent Content() => new(CustomerKind, CustomerName.Of(Name));
}

/// <summary>One row of <c>core.CustomerTakenOn</c> (MG3 R12): the take-on record of a customer. Never changed.</summary>
public sealed class CustomerTakenOnRecord
{
    public required string CustomerNumber { get; set; }

    /// <summary>The batch that brought it.</summary>
    public required int BatchNumber { get; set; }
}

/// <summary>One row of <c>core.AccountTakenOn</c> (MG3 R15): the take-on record of an account. Never changed.</summary>
public sealed class AccountTakenOnRecord
{
    public required long AccountId { get; set; }

    /// <summary>The batch that brought it.</summary>
    public required int BatchNumber { get; set; }

    /// <summary>The day as at which it was taken on.</summary>
    public required BusinessDate AsAt { get; set; }

    /// <summary>The day after, which the database works out, and a foreign key keeps the opening date of the account. No code writes it.</summary>
    public BusinessDate OpenedOn { get; private set; }

    /// <summary>The day on which it was first opened, where it was kept before.</summary>
    public required BusinessDate FirstOpenedOn { get; set; }

    /// <summary>The day since which it was unused there.</summary>
    public required BusinessDate UnusedSince { get; set; }

    /// <summary>What it says.</summary>
    public Reads.AccountTakeOn TakeOn() => new(Ledger.Domain.BatchNumber.Of(BatchNumber), AsAt, FirstOpenedOn, UnusedSince);
}

/// <summary>One row of <c>core.Account</c> (CL2 R11). Never changed: what changes of an account is kept beside it.</summary>
public sealed class AccountRecord
{
    /// <summary>The id that the database gives, by which the ledger knows the account. It may have gaps.</summary>
    public long AccountId { get; set; }

    /// <summary>The account number, as the account number rule spells it.</summary>
    public required string AccountNumber { get; set; }

    public required string CustomerNumber { get; set; }

    /// <summary>The currency, which a foreign key keeps the currency of the GL account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The GL account that the account stands under.</summary>
    public required string GlAccountNumber { get; set; }

    /// <summary>Always true. It is there for the foreign key: accounts stand only under a GL account that has a subledger.</summary>
    public bool HasSubledger { get; set; } = true;

    /// <summary>
    /// The product that the account runs under, whose currency and GL account a foreign key keeps the account's, or null for one that was opened
    /// before there were products (PE1 R4).
    /// </summary>
    public string? ProductCode { get; set; }

    /// <summary>The business date on which it was opened.</summary>
    public required BusinessDate OpenedOn { get; set; }

    public required string OpenedBy { get; set; }

    public required DateTimeOffset OpenedAt { get; set; }

    /// <summary>The request id of its opening.</summary>
    public required string RequestId { get; set; }

    /// <summary>What it is to a posting (CL7 R12).</summary>
    public PostingAccount ToAPosting() =>
        new(Ledger.Domain.AccountId.Of(AccountId), Domain.AccountNumber.Of(AccountNumber), Currency, Ledger.Domain.GlAccountNumber.Of(GlAccountNumber), OpenedOn);

    /// <summary>The product that it runs under, or null.</summary>
    public ProductCode? Product() => ProductCode is null ? null : Products.Domain.ProductCode.Of(ProductCode);

    /// <summary>
    /// What was said of it when it was opened, or null for one that was opened before there were products: something else was said of it, which no
    /// request says any more (PE1 R17).
    /// </summary>
    public AccountContent? Content() => Product() is { } product ? new(Domain.CustomerNumber.Of(CustomerNumber), product) : null;
}

/// <summary>
/// One row of <c>core.AccountBalance</c> (CL7 R8, CL5 R5, PE5 R5): the balance row of an account, which says what the account is now. The opening of
/// the account writes it. Every posting that names the account updates it, and so does whatever holds, freezes or closes the account. It is
/// never removed.
/// </summary>
public sealed class AccountBalanceRecord
{
    private decimal _keptBalance;
    private decimal _amountOnHold;

    /// <summary>The account. There is one row for it.</summary>
    public required long AccountId { get; set; }

    /// <summary>The currency of the kept balance, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The credits less the debits of every line that names the account. It may be below zero.</summary>
    public required Money KeptBalance
    {
        get => Money.Of(_keptBalance, Currency);
        set => _keptBalance = Columns.AmountOf(value, Currency);
    }

    /// <summary>The line number of the last line that names the account, and 0 when none does.</summary>
    public required long LastLineNumber { get; set; }

    /// <summary>The sum of the money of the holds of the account that are in place. Never below zero.</summary>
    public required Money AmountOnHold
    {
        get => Money.Of(_amountOnHold, Currency);
        set => _amountOnHold = Columns.AmountOf(value, Currency);
    }

    public required AccountState AccountState { get; set; }

    /// <summary>The account freeze in place, which a foreign key keeps one of the account, or null.</summary>
    public long? AccountFreezeId { get; set; }

    /// <summary>What that account freeze blocks. Null exactly when there is none.</summary>
    public FreezeBlocks? FreezeBlocks { get; set; }

    /// <summary>The business date since which the account is unused.</summary>
    public required BusinessDate UnusedSince { get; set; }

    /// <summary>The balance row that the opening or the taking on of an account writes.</summary>
    public static AccountBalanceRecord Of(AccountRecord account, AccountBalance balance) =>
        new()
        {
            AccountId = account.AccountId,
            Currency = account.Currency,
            KeptBalance = balance.Kept,
            LastLineNumber = balance.LastLineNumber,
            AmountOnHold = balance.OnHold,
            AccountState = balance.State,
            AccountFreezeId = balance.Freeze?.Id.Value,
            FreezeBlocks = balance.Freeze?.Blocks,
            UnusedSince = balance.UnusedSince,
        };

    /// <summary>Makes the row hold this balance, and what else the account is from now on.</summary>
    public void Hold(AccountBalance balance)
    {
        (KeptBalance, LastLineNumber, AmountOnHold, AccountState) = (balance.Kept, balance.LastLineNumber, balance.OnHold, balance.State);
        (AccountFreezeId, FreezeBlocks, UnusedSince) = (balance.Freeze?.Id.Value, balance.Freeze?.Blocks, balance.UnusedSince);
    }

    /// <summary>The balance that the row holds, and what else the account is now.</summary>
    public AccountBalance Balance() => AccountBalance.Of(
        KeptBalance,
        LastLineNumber,
        AmountOnHold,
        AccountState,
        AccountFreezeId is { } freeze ? new AccountFreezeInPlace(Domain.AccountFreezeId.Of(freeze), FreezeBlocks!.Value) : null,
        UnusedSince);
}

/// <summary>One row of <c>core.Hold</c> (CL5 R10): a hold that was placed. Never changed: its release is a row of its own.</summary>
public sealed class HoldRecord
{
    private decimal _amount;

    /// <summary>The hold id, which the database gives. It may have gaps.</summary>
    public long HoldId { get; set; }

    public required long AccountId { get; set; }

    /// <summary>The currency of the money, which a foreign key keeps the currency of the account.</summary>
    public required Currency Currency { get; set; }

    /// <summary>The money that is set aside, above zero.</summary>
    public required Money Amount
    {
        get => Money.Of(_amount, Currency);
        set => _amount = Columns.AmountOf(value, Currency);
    }

    /// <summary>The stated reason, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The business date on which it was placed.</summary>
    public required BusinessDate PlacedOn { get; set; }

    public required string PlacedBy { get; set; }

    public required DateTimeOffset PlacedAt { get; set; }

    /// <summary>The request id of its placing.</summary>
    public required string RequestId { get; set; }

    /// <summary>What it says while it has no release.</summary>
    public Reads.HoldInPlace InPlace() => new(Domain.HoldId.Of(HoldId), Amount, StatedReason.Of(Reason), PlacedOn, PlacedBy, PlacedAt);

    /// <summary>What was asked for when it was placed.</summary>
    public HoldContent Content() => new(Ledger.Domain.AccountId.Of(AccountId), Amount, StatedReason.Of(Reason));
}

/// <summary>One row of <c>core.HoldRelease</c> (CL5 R10): the release of a hold, once. A hold with none is in place.</summary>
public sealed class HoldReleaseRecord
{
    public required long HoldId { get; set; }

    /// <summary>The stated reason, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The business date on which it was released.</summary>
    public required BusinessDate ReleasedOn { get; set; }

    public required string ReleasedBy { get; set; }

    public required DateTimeOffset ReleasedAt { get; set; }
}

/// <summary>One row of <c>core.AccountFreeze</c> (CL5 R13): an account freeze that was placed. Never changed: its lifting is a row of its own.</summary>
public sealed class AccountFreezeRecord
{
    /// <summary>The account freeze id, which the database gives. It may have gaps.</summary>
    public long AccountFreezeId { get; set; }

    public required long AccountId { get; set; }

    public required FreezeBlocks Blocks { get; set; }

    /// <summary>The stated reason, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The business date on which it was placed.</summary>
    public required BusinessDate PlacedOn { get; set; }

    public required string PlacedBy { get; set; }

    public required DateTimeOffset PlacedAt { get; set; }

    /// <summary>The request id of its placing.</summary>
    public required string RequestId { get; set; }

    /// <summary>What was asked for when it was placed.</summary>
    public AccountFreezeContent Content() => new(Ledger.Domain.AccountId.Of(AccountId), Blocks, StatedReason.Of(Reason));

    /// <summary>What it says while it has no lifting.</summary>
    public Reads.AccountFreeze InPlace() => new(Domain.AccountFreezeId.Of(AccountFreezeId), Blocks, StatedReason.Of(Reason), PlacedOn, PlacedBy, PlacedAt);
}

/// <summary>One row of <c>core.AccountFreezeLift</c> (CL5 R13): the lifting of an account freeze, once. A freeze with none is in place.</summary>
public sealed class AccountFreezeLiftRecord
{
    public required long AccountFreezeId { get; set; }

    /// <summary>The stated reason, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The business date on which it was lifted.</summary>
    public required BusinessDate LiftedOn { get; set; }

    public required string LiftedBy { get; set; }

    public required DateTimeOffset LiftedAt { get; set; }
}

/// <summary>One row of <c>core.AccountStateChange</c> (CL5 R16): a change of the state of an account. Never changed. An account has gone through its changes in the order of their ids.</summary>
public sealed class AccountStateChangeRecord
{
    public long AccountStateChangeId { get; set; }

    public required long AccountId { get; set; }

    /// <summary>The state that the account left.</summary>
    public required AccountState FromState { get; set; }

    /// <summary>The state that it went to.</summary>
    public required AccountState ToState { get; set; }

    /// <summary>The stated reason, in the words of who asked.</summary>
    public required string Reason { get; set; }

    /// <summary>The business date of the change.</summary>
    public required BusinessDate ChangedOn { get; set; }

    public required string ChangedBy { get; set; }

    public required DateTimeOffset ChangedAt { get; set; }

    /// <summary>The request id of the change.</summary>
    public required string RequestId { get; set; }

    /// <summary>The change, as a read of the changes of an account gives it.</summary>
    public Reads.AccountStateChange Change() =>
        new(Domain.AccountStateChangeId.Of(AccountStateChangeId), FromState, ToState, StatedReason.Of(Reason), ChangedOn, ChangedBy, ChangedAt);

    /// <summary>What was asked for.</summary>
    public AccountStateChangeContent Content() => new(Ledger.Domain.AccountId.Of(AccountId), ToState, StatedReason.Of(Reason));
}

/// <summary>One row of <c>core.ProofRun</c> (CL6 R9): one making of the two proofs of the books, with what it found. Never changed.</summary>
public sealed class ProofRunRecord
{
    /// <summary>The proof run id, which the database gives. It may have gaps.</summary>
    public long ProofRunId { get; set; }

    /// <summary>The request id of the request that asked for it.</summary>
    public required string RequestId { get; set; }

    /// <summary>The business date on which it was made.</summary>
    public required BusinessDate RunOn { get; set; }

    /// <summary>What it says of the books, which the database keeps to the three counts.</summary>
    public required ProvedBooks Books { get; set; }

    /// <summary>The number of the currencies of the trial balance that were not balanced.</summary>
    public required int UnbalancedCurrencies { get; set; }

    /// <summary>The number of the GL accounts of the comparison that did not agree.</summary>
    public required int DifferingGlAccounts { get; set; }

    /// <summary>The number of all the accounts that differed.</summary>
    public required int DifferingAccounts { get; set; }

    public required string RunBy { get; set; }

    public required DateTimeOffset RunAt { get; set; }

    /// <summary>The proof run as it was recorded.</summary>
    public Proofs.ProofRun ProofRun() =>
        new(Domain.ProofRunId.Of(ProofRunId), RunOn, ProofFindings.Of(UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts), RunBy, RunAt);
}
