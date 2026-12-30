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
    private readonly List<StandInEntry> _otherSide = [];
    private readonly Product _product;
    private decimal _shift;

    internal StandInAccount(StandIn bank, long id, string accountNumber, Product product, StandInCustomer? customer)
    {
        _bank = bank;
        _product = product;
        Id = id;
        AccountNumber = accountNumber;
        ProductId = product.Id;
        Currency = product.Currency;
        DecimalPlaces = product.DecimalPlaces;
        Customer = customer;
        Rate = product.Rate;
    }

    public long Id { get; }

    /// <summary>The account number, which is the external id in Fineract (LG2 R24).</summary>
    public string AccountNumber { get; }

    public long ProductId { get; }

    public string Currency { get; }

    public int DecimalPlaces { get; }

    public bool Closed { get; private set; }

    /// <summary>The customer, or null for an account of a test that names none.</summary>
    public StandInCustomer? Customer { get; }

    /// <summary>The id of the customer that the list of accounts gives. A test can make it one that no customer has.</summary>
    public long ClientId { get => _clientId ?? Customer?.Id ?? 1; set => _clientId = value; }

    private long? _clientId;

    /// <summary>The account's own rate, that of its product when it was opened (LG6 R74).</summary>
    public decimal Rate { get; set; }

    /// <summary>Whether the list of accounts gives the account no external id.</summary>
    public bool HasNoExternalId { get; set; }

    public DateOnly? SubmittedOn { get; set; }

    /// <summary>The date it was approved, or null for an account that never was (LG6 R80).</summary>
    public DateOnly? ApprovedOn { get; set; }

    public DateOnly? ActivatedOn { get; set; }

    public DateOnly? ClosedOn { get; private set; }

    /// <summary>The figure of interest that the test gives, as a number's text, and the date beside it. The stand-in works out no interest.</summary>
    public string InterestNotPosted { get; private set; } = "0";

    public DateOnly? InterestAsAt { get; private set; }

    internal Product Product => _product;

    /// <summary>The account is submitted, approved and activated on a date.</summary>
    public StandInAccount OpenedOn(DateOnly date)
    {
        (SubmittedOn, ApprovedOn, ActivatedOn) = (date, date, date);
        return this;
    }

    /// <summary>Gives the account a figure of interest and the date it is as at (LG5 R13).</summary>
    public StandInAccount ShowsInterest(decimal figure, DateOnly? asAt)
    {
        lock (_bank.Gate)
        {
            (InterestNotPosted, InterestAsAt) = (figure.ToString("F6", System.Globalization.CultureInfo.InvariantCulture), asAt);
            return this;
        }
    }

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

    /// <summary>Every journal entry of the account that is listed, on either side, by id.</summary>
    internal IReadOnlyList<StandInEntry> BothSides =>
        [.. _entries.Concat(_otherSide).Where(entry => !Transaction(entry.TransactionId).HeldBack).OrderBy(entry => entry.Id)];

    /// <summary>
    /// The running balance beside each transaction, by the transaction's id: in the order of the dates, on one date an
    /// interest posting before its tax, and then in the order of the ids, and zero beside one that was undone (LG6 R20). A
    /// hold is taken off, and its release puts it back (LG6 R40).
    /// </summary>
    internal IReadOnlyDictionary<long, decimal> RunningBalances()
    {
        var (balance, balances) = (0m, new Dictionary<long, decimal>());
        foreach (var transaction in _transactions.OrderBy(tx => tx.Date).ThenBy(tx => tx.Kind == TransactionKind.WithholdTax).ThenBy(tx => tx.Id))
        {
            var counts = transaction is { Reversed: false, HeldBack: false };
            balance += !counts ? 0m : transaction.IsCredit ? transaction.Amount : -transaction.Amount;
            balances.Add(transaction.Id, counts ? balance : 0m);
        }

        return balances;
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
    public long Hold(decimal amount, string? externalId = null) => Book(TransactionKind.OnHold, debit: null, amount, externalId: externalId);

    /// <summary>The release of a hold: as the hold.</summary>
    public long Release(long hold, string? externalId = null)
    {
        lock (_bank.Gate)
        {
            var release = Book(TransactionKind.Release, debit: null, Transaction(hold).Amount, externalId: externalId);
            Replace(Transaction(hold) with { ReleaseId = release });
            return release;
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
                if (_otherSide.Find(entry => entry.TransactionId == transaction) is { } other)
                {
                    _otherSide.Add(other with { Id = _bank.NextEntryId++, Debit = !other.Debit, SubmittedOn = _bank.Today });
                }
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
    public void Close(DateOnly? on = null)
    {
        lock (_bank.Gate)
        {
            Closed = true;
            ClosedOn = on;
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
                // The debit comes first, as in Fineract's journal. Only a product with its accounting has the other side.
                var other = _product.OtherSideOf(kind);
                StandInEntry Entry(bool onDebit, long? glAccount) =>
                    new(_bank.NextEntryId++, transaction.Id, kind, onDebit, amount, transaction.Date, today) { GlAccountId = glAccount };
                if (other is not null && !side)
                {
                    _otherSide.Add(Entry(true, other));
                }

                _entries.Add(Entry(side, _product.ControlAccountId));
                if (other is not null && side)
                {
                    _otherSide.Add(Entry(false, other));
                }
            }

            return transaction.Id;
        }
    }

    private StandInTransaction Transaction(long id) =>
        _transactions.Find(tx => tx.Id == id) ?? throw new ArgumentException($"The account {AccountNumber} has no transaction {id}.", nameof(id));

    private void Replace(StandInTransaction transaction) => _transactions[_transactions.FindIndex(tx => tx.Id == transaction.Id)] = transaction;

    private decimal Sum(TransactionKind kind) => _transactions.Where(tx => tx.Kind == kind).Sum(tx => tx.Amount);
}
