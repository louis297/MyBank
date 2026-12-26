using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Store;

/// <summary>
/// The balance rows of the accounts that a use case names, each held with an update lock to the end of the transaction (CL7 R9, CL5 R6):
/// whatever changes one account is done one after the other. It is the only code that writes what an account is (CL7 R10, CL5 R5, PE5 R5).
/// </summary>
internal sealed class LockedBalances
{
    private readonly AccountsDbContext _context;
    private readonly Dictionary<AccountId, AccountBalanceRecord> _rows = [];

    private LockedBalances(AccountsDbContext context) => _context = context;

    /// <summary>
    /// Takes the lock on each of the accounts, in ascending order of their account ids and each by a statement of its own, and reads its
    /// balance. The business date lock is taken before them.
    /// </summary>
    public static async Task<LockedBalances> Take(AccountsDbContext context, IEnumerable<AccountId> accounts, CancellationToken cancellationToken)
    {
        var locked = new LockedBalances(context);
        foreach (var account in accounts.Distinct().OrderBy(account => account.Value))
        {
            var rows = await context.AccountBalances
                .FromSql($"SELECT * FROM core.AccountBalance WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE AccountId = {account.Value}")
                .ToListAsync(cancellationToken);
            locked._rows.Add(account, rows.SingleOrDefault() ?? throw new InvalidOperationException($"The account with the id {account} has no balance row."));
        }

        return locked;
    }

    /// <summary>The balance of one of the accounts.</summary>
    public AccountBalance Of(AccountId account) => _rows[account].Balance();

    /// <summary>The line numbers that the lines of a posting take which name one of the accounts (R10), each by the place of its line.</summary>
    /// <param name="named">The account that each line names, or none, in the order of their places.</param>
    public IReadOnlyDictionary<int, LineNumber> NextLineNumbers(IReadOnlyList<AccountId?> named) =>
        _rows.SelectMany(its => its.Value.Balance().NextLineNumbers(its.Key, named)).ToDictionary();

    /// <summary>
    /// Moves the balance of each of the accounts that the lines of a posting name, which was just written and is no use of them: a reversal, or a posting
    /// of the bank's own.
    /// </summary>
    public Task Move(IReadOnlyList<PostingLine> lines, CancellationToken cancellationToken) => Move(lines, balance => balance, cancellationToken);

    /// <summary>The same for a posting that is a use of them (PE5 R5): each is unused since its booking date.</summary>
    public Task MoveByAUse(IReadOnlyList<PostingLine> lines, BusinessDate bookingDate, CancellationToken cancellationToken) =>
        Move(lines, balance => balance.UsedOn(bookingDate), cancellationToken);

    private Task Move(IReadOnlyList<PostingLine> lines, Func<AccountBalance, AccountBalance> andThen, CancellationToken cancellationToken)
    {
        foreach (var account in lines.Select(line => line.Account).OfType<AccountId>().Distinct())
        {
            _rows[account].Hold(andThen(_rows[account].Balance().After(account, lines)));
        }

        return _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Writes what some of the accounts are from now on, with whatever else the context was given to write.</summary>
    public Task Become(IReadOnlyCollection<(AccountId Account, AccountBalance Balance)> accounts, CancellationToken cancellationToken)
    {
        foreach (var (account, balance) in accounts)
        {
            _rows[account].Hold(balance);
        }

        return _context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Writes what one of the accounts is from now on, with whatever else the context was given to write.</summary>
    public Task Becomes(AccountId account, AccountBalance balance, CancellationToken cancellationToken) => Become([(account, balance)], cancellationToken);
}
