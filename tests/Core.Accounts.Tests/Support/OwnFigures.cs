using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>What an answer said of a request: it was done, it had been done before, or it is refused.</summary>
internal enum Told
{
    Done,
    AlreadyDone,
    Refused,
}

/// <summary>A line of a posting that the test asked for: a GL account, a side, an amount in its currency, and the account that it names, or none.</summary>
internal sealed record OwnLine(GlAccountNumber GlAccount, Side Side, Money Money, AccountNumber? Account = null);

/// <summary>What the test holds an account to be.</summary>
internal sealed class OwnAccount(GlAccountNumber glAccount, Currency currency)
{
    public GlAccountNumber GlAccount { get; } = glAccount;

    public Currency Currency { get; } = currency;

    /// <summary>The credits less the debits that were posted to it.</summary>
    public Money Balance { get; set; } = Money.Zero(currency);

    /// <summary>The money of its holds that are in place.</summary>
    public Dictionary<HoldId, Money> Holds { get; } = [];

    public Money OnHold => Holds.Values.Aggregate(Money.Zero(Currency), (sum, hold) => sum + hold);

    public AccountState State { get; set; } = AccountState.Open;

    /// <summary>The account freeze that is in place, or none.</summary>
    public AccountFreezeId? Freeze { get; set; }

    /// <summary>The last business date on which a posting with an earlier value date was booked to it, or none.</summary>
    public BusinessDate? BackDatedOn { get; set; }
}

/// <summary>
/// The figures of a test beside those of the core (CL6 R19): what each account and each GL account ought to read as. They move only by what an
/// answer said was done, and never by what the core's tables hold: they are a path of their own to the same figures.
/// </summary>
internal sealed class OwnFigures
{
    private readonly Dictionary<GlAccountNumber, (Money Debits, Money Credits)> _glAccounts = [];
    private readonly Dictionary<AccountNumber, OwnAccount> _accounts = [];

    public IReadOnlyDictionary<GlAccountNumber, (Money Debits, Money Credits)> GlAccounts => _glAccounts;

    public IReadOnlyDictionary<AccountNumber, OwnAccount> Accounts => _accounts;

    public void Opened(GlAccountNumber glAccount, Currency currency) => _glAccounts.Add(glAccount, (Money.Zero(currency), Money.Zero(currency)));

    public void Opened(AccountNumber account, GlAccountNumber glAccount, Currency currency) => _accounts.Add(account, new OwnAccount(glAccount, currency));

    /// <summary>What an answer said of a request to post these lines.</summary>
    public void Posting(Told told, IReadOnlyList<OwnLine> lines)
    {
        if (told != Told.Done)
        {
            return;
        }

        foreach (var line in lines)
        {
            var (debits, credits) = _glAccounts[line.GlAccount];
            _glAccounts[line.GlAccount] = line.Side == Side.Debit ? (debits + line.Money, credits) : (debits, credits + line.Money);
            if (line.Account is { } account)
            {
                _accounts[account].Balance += line.Side == Side.Credit ? line.Money : -line.Money;
            }
        }
    }

    /// <summary>What an answer said of a request to post these lines on a business date with an earlier value date (PE6 R8).</summary>
    public void BackDated(Told told, IReadOnlyList<OwnLine> lines, BusinessDate on) => When(told, () =>
    {
        foreach (var account in lines.Select(line => line.Account).OfType<AccountNumber>())
        {
            _accounts[account].BackDatedOn = on;
        }
    });

    /// <summary>What an answer said of a request to place a hold, which got this id when it was done.</summary>
    public void Hold(Told told, AccountNumber account, HoldId? hold, Money money) => When(told, () => _accounts[account].Holds.Add(hold!, money));

    public void Release(Told told, AccountNumber account, HoldId hold) => When(told, () => _accounts[account].Holds.Remove(hold));

    /// <summary>What an answer said of a request to freeze an account, which got this id when it was done.</summary>
    public void Freeze(Told told, AccountNumber account, AccountFreezeId? freeze) => When(told, () => _accounts[account].Freeze = freeze);

    public void Lift(Told told, AccountNumber account) => When(told, () => _accounts[account].Freeze = null);

    public void State(Told told, AccountNumber account, AccountState state) => When(told, () => _accounts[account].State = state);

    private static void When(Told told, Action move)
    {
        if (told == Told.Done)
        {
            move();
        }
    }
}
