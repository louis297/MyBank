namespace MyBank.FineractStandIn;

/// <summary>What is blocked on an account: nothing, the debits, the credits, or both, as the commands of LG6 R72 have it.</summary>
public enum AccountBlock
{
    None,
    Debits,
    Credits,
    Both,
}

/// <summary>
/// An account of the stand-in, with what a test asks of it (CH9 R32). Each method does what the rule of LG6 it names
/// says Fineract does, and nothing else.
/// </summary>
public sealed class StandInAccount
{
    private readonly StandIn _bank;
    private readonly List<StandInTransaction> _transactions = [];
    private readonly List<StandInEntry> _entries = [];
    private decimal _shift;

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

    /// <summary>What is blocked on the account (LG6 R72).</summary>
    public AccountBlock Blocked { get; private set; }

    /// <summary>Every transaction, by id, one held back included.</summary>
    public IReadOnlyList<StandInTransaction> Transactions
    {
        get
        {
            lock (_bank.Gate)
            {
                return [.. _transactions.OrderBy(tx => tx.Id)];
            }
        }
    }

    /// <summary>The journal entries that are listed, by id.</summary>
    public IReadOnlyList<StandInEntry> Entries
    {
        get
        {
            lock (_bank.Gate)
            {
                return [.. _entries.Where(entry => !Transaction(entry.TransactionId).HeldBack).OrderBy(entry => entry.Id)];
            }
        }
    }

    /// <summary>The account's <c>accountBalance</c>: what the listed entries add up to, and what a test shifted it by.</summary>
    public decimal Balance
    {
        get
        {
            lock (_bank.Gate)
            {
                return Entries.Sum(entry => entry.Debit ? -entry.Amount : entry.Amount) + _shift;
            }
        }
    }

    /// <summary>The balance less what is on hold.</summary>
    public decimal AvailableBalance
    {
        get
        {
            lock (_bank.Gate)
            {
                return Balance - Sum(TransactionKind.OnHold) + Sum(TransactionKind.Release);
            }
        }
    }

    /// <summary>A deposit. Gives back the id of the transaction, as every method below that books one.</summary>
    public long Deposit(decimal amount, DateOnly? date = null, bool heldBack = false, string? externalId = null) =>
        Book(TransactionKind.Deposit, debit: false, amount, date, heldBack, externalId);

    public long Withdraw(decimal amount, DateOnly? date = null, bool heldBack = false, string? externalId = null) =>
        Book(TransactionKind.Withdrawal, debit: true, amount, date, heldBack, externalId);

    /// <summary>An interest posting of the amount the test gives. One of zero has no journal entry (LG6 R19, R41).</summary>
    public long PostInterest(decimal amount, DateOnly? date = null) =>
        Book(TransactionKind.InterestPosting, debit: amount == 0m ? null : false, amount, date);

    public long WithholdTax(decimal amount, DateOnly? date = null) => Book(TransactionKind.WithholdTax, debit: true, amount, date);

    /// <summary>A hold: a transaction, no journal entry, and the same balance (LG6 R40).</summary>
    public long Hold(decimal amount) => Book(TransactionKind.OnHold, debit: null, amount);

    /// <summary>The release of a hold: as the hold.</summary>
    public long Release(long hold)
    {
        lock (_bank.Gate)
        {
            return Book(TransactionKind.Release, debit: null, Transaction(hold).Amount);
        }
    }

    /// <summary>
    /// The undo of a transaction (LG6 R33, R34): it is marked in place, a journal entry on the other side is added, and
    /// the balance is put back. A second undo changes nothing.
    /// </summary>
    public void Undo(long transaction)
    {
        lock (_bank.Gate)
        {
            var undone = Transaction(transaction);
            if (undone.Reversed)
            {
                return;
            }

            Replace(undone with { Reversed = true });
            if (_entries.Find(entry => entry.TransactionId == transaction) is { } first)
            {
                _entries.Add(first with { Id = _bank.NextEntryId++, Debit = !first.Debit, SubmittedOn = _bank.Today });
            }
        }
    }

    /// <summary>Lets a transaction go that was held back: it and its entry are listed, at the place of their ids (LG6 R52).</summary>
    public void LetGo(long transaction)
    {
        lock (_bank.Gate)
        {
            Replace(Transaction(transaction) with { HeldBack = false });
        }
    }

    /// <summary>Gives the account a balance its journal does not add up to: this much more.</summary>
    public void ShiftBalance(decimal by)
    {
        lock (_bank.Gate)
        {
            _shift += by;
        }
    }

    /// <summary>Closes the account. Its history stays, and it takes no booking any more (LG6 R71).</summary>
    public void Close()
    {
        lock (_bank.Gate)
        {
            Closed = true;
        }
    }

    /// <summary>Blocks the account for debits, for credits or for both, in place of any block it has (LG6 R72).</summary>
    public void Block(AccountBlock block)
    {
        lock (_bank.Gate)
        {
            Blocked = block;
        }
    }

    /// <summary>Takes the block off.</summary>
    public void Unblock() => Block(AccountBlock.None);

    /// <summary>
    /// Books a transaction with the next id, on the business date, and its entry on the control account with the next
    /// entry id (LG6 R11, R27, R41). With no side there is no entry.
    /// </summary>
    private long Book(TransactionKind kind, bool? debit, decimal amount, DateOnly? date = null, bool heldBack = false, string? externalId = null)
    {
        lock (_bank.Gate)
        {
            var today = _bank.Today;
            var transaction = new StandInTransaction(_bank.NextTransactionId++, kind, amount, date ?? today, today, Reversed: false, heldBack, externalId);
            _transactions.Add(transaction);
            if (debit is { } side)
            {
                _entries.Add(new StandInEntry(_bank.NextEntryId++, transaction.Id, kind, side, amount, transaction.Date, today));
            }

            return transaction.Id;
        }
    }

    private StandInTransaction Transaction(long id) =>
        _transactions.Find(tx => tx.Id == id) ?? throw new ArgumentException($"The account {AccountNumber} has no transaction {id}.", nameof(id));

    private void Replace(StandInTransaction transaction) => _transactions[_transactions.FindIndex(tx => tx.Id == transaction.Id)] = transaction;

    private decimal Sum(TransactionKind kind) => _transactions.Where(tx => tx.Kind == kind).Sum(tx => tx.Amount);
}
