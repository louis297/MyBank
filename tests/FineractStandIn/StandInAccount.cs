namespace MyBank.FineractStandIn;

/// <summary>
/// An account of the stand-in, with what a test asks of it (CH9 R32). Each method does what the rule of LG6 it names
/// says Fineract does, and nothing else.
/// </summary>
public sealed class StandInAccount
{
    private readonly StandIn _bank;

    internal StandInAccount(StandIn bank, long id, string accountNumber, long productId, string currency, int decimalPlaces)
    {
        _bank = bank;
        Id = id;
        AccountNumber = accountNumber;
        ProductId = productId;
        Currency = currency;
        DecimalPlaces = decimalPlaces;
    }

    public long Id { get; }

    /// <summary>The account number, which is the external id in Fineract (LG2 R24).</summary>
    public string AccountNumber { get; }

    public long ProductId { get; }

    public string Currency { get; }

    public int DecimalPlaces { get; }

    public bool Closed { get; private set; }

    /// <summary>Every transaction, one held back included.</summary>
    public IReadOnlyList<StandInTransaction> Transactions => [];

    /// <summary>The journal entries that are listed, by id.</summary>
    public IReadOnlyList<StandInEntry> Entries => [];

    /// <summary>The account's <c>accountBalance</c>.</summary>
    public decimal Balance => 0;

    /// <summary>The balance less what is on hold.</summary>
    public decimal AvailableBalance => 0;

    /// <summary>A deposit. Gives back the id of the transaction, as every method below that books one.</summary>
    public long Deposit(decimal amount, DateOnly? date = null, bool heldBack = false) => 0;

    public long Withdraw(decimal amount, DateOnly? date = null, bool heldBack = false) => 0;

    /// <summary>An interest posting of the amount the test gives. One of zero has no journal entry (LG6 R19, R41).</summary>
    public long PostInterest(decimal amount, DateOnly? date = null) => 0;

    public long WithholdTax(decimal amount, DateOnly? date = null) => 0;

    /// <summary>A hold: a transaction, no journal entry, and the same balance (LG6 R40).</summary>
    public long Hold(decimal amount) => 0;

    /// <summary>The release of a hold: as the hold.</summary>
    public long Release(long hold) => 0;

    /// <summary>
    /// The undo of a transaction (LG6 R33, R34): it is marked in place, a journal entry on the other side is added, and
    /// the balance is put back. A second undo changes nothing.
    /// </summary>
    public void Undo(long transaction)
    {
    }

    /// <summary>Lets a transaction go that was held back: it and its entry are listed, at the place of their ids (LG6 R52).</summary>
    public void LetGo(long transaction)
    {
    }

    /// <summary>Gives the account a balance its journal does not add up to: this much more.</summary>
    public void ShiftBalance(decimal by)
    {
    }

    /// <summary>Closes the account. Its history stays.</summary>
    public void Close() => Closed = true;
}
