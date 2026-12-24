using MyBank.Core.Accounts.Domain;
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

    /// <summary>The business date on which it was opened.</summary>
    public required BusinessDate OpenedOn { get; set; }

    public required string OpenedBy { get; set; }

    public required DateTimeOffset OpenedAt { get; set; }

    /// <summary>The request id of its opening.</summary>
    public required string RequestId { get; set; }

    /// <summary>What was said of it when it was opened.</summary>
    public AccountContent Content() => new(Domain.CustomerNumber.Of(CustomerNumber), Currency, Ledger.Domain.GlAccountNumber.Of(GlAccountNumber));
}
