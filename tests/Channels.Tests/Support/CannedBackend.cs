using System.Collections.Concurrent;
using System.Globalization;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The canned backend (CH2, "Words used below"): an implementation of the reading side of the port whose activity,
/// balance and answers a test writes. Its positions are <c>after:n</c>, where n is how many items came before.
/// </summary>
public sealed class CannedBackend(string name = CannedBackend.DefaultName) : IBackendActivity, IBackendBusinessDate
{
    public const string DefaultName = "canned";

    private readonly ConcurrentDictionary<string, CannedAccount> _accounts = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly List<string> _asked = [];

    private int _businessDateCalls;
    private int _open;
    private int _mostAtOnce;

    public string Name { get; } = name;

    /// <summary>The business date it gives, when the test set one.</summary>
    public BusinessDate? BusinessDate { get; set; }

    /// <summary>When set, the business date is answered unreachable with this reason.</summary>
    public string? BusinessDateUnreachable { get; set; }

    /// <summary>When set, awaited before every answer of the business date: a test can keep it waiting, or throw.</summary>
    public Func<CancellationToken, Task>? BusinessDateBefore { get; set; }

    /// <summary>How often the business date was asked for.</summary>
    public int BusinessDateCalls => Volatile.Read(ref _businessDateCalls);

    /// <summary>The account of the number, made with no activity on first use.</summary>
    public CannedAccount Account(string number, string currency = "NZD") =>
        _accounts.GetOrAdd(number, _ => new CannedAccount(Name, Currency.FromCode(currency)));

    /// <summary>How many reads all its accounts were asked.</summary>
    public int Calls() => _accounts.Values.Sum(account => account.Calls);

    /// <summary>The account number of each read of activity that it was asked, in order (CH11 R19).</summary>
    public IReadOnlyList<string> Asked
    {
        get
        {
            lock (_gate)
            {
                return [.. _asked];
            }
        }
    }

    /// <summary>The most reads of activity that were ever open at once (CH11 R19).</summary>
    public int MostAtOnce => Volatile.Read(ref _mostAtOnce);

    public async Task<ActivityAnswer> ActivityAfter(AccountNumber account, IntakePosition? position, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _asked.Add(account.Text);
            _mostAtOnce = Math.Max(_mostAtOnce, ++_open);
        }

        try
        {
            return _accounts.TryGetValue(account.Text, out var found) ? await found.Answer(position, cancellationToken) : new ActivityAnswer.UnknownAccount();
        }
        finally
        {
            lock (_gate)
            {
                _open--;
            }
        }
    }

    /// <summary>
    /// Waits until it is cut off, and then fails as an adapter does that does not say that it was cut off: with an exception that is no
    /// cancellation. It is for <see cref="BusinessDateBefore"/>.
    /// </summary>
    public static async Task FailsWhenCutOff(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException("The canned backend fails as it is cut off.");
        }
    }

    public async Task<BusinessDateAnswer> CurrentBusinessDate(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _businessDateCalls);
        if (BusinessDateBefore is { } before)
        {
            await before(cancellationToken);
        }

        return BusinessDateUnreachable is { } reason
            ? new BusinessDateAnswer.Unreachable(reason)
            : new BusinessDateAnswer.Found(BusinessDate ?? throw new InvalidOperationException("The test set no business date."));
    }
}

/// <summary>One account of the canned backend: its activity and what it answers.</summary>
public sealed class CannedAccount(string backend, Currency currency)
{
    private readonly Lock _gate = new();
    private readonly List<ActivityItem> _items = [];
    private TaskCompletionSource? _held;
    private int _calls;

    public static readonly BusinessDate DefaultDate = Primitives.BusinessDate.Of(2026, 12, 5);

    public Currency Currency { get; } = currency;

    /// <summary>How many items a page holds at most.</summary>
    public int PageSize { get; set; } = ActivityPage.MaxItems;

    /// <summary>The balance it gives on the last page. With none, the sum of its activity.</summary>
    public Money? Balance { get; set; }

    /// <summary>When set, every read is answered unknown account.</summary>
    public bool Unknown { get; set; }

    /// <summary>When set, every read is answered unreachable with this reason.</summary>
    public string? Unreachable { get; set; }

    /// <summary>When set, every read throws it.</summary>
    public Exception? Throws { get; set; }

    /// <summary>When set, asked first: an answer it gives is given in place of the canned one.</summary>
    public Func<IntakePosition?, ActivityAnswer?>? Override { get; set; }

    /// <summary>When set, awaited before every answer: a test can keep a read waiting.</summary>
    public Func<CancellationToken, Task>? Before { get; set; }

    /// <summary>How many reads it was asked.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Holds back the answer of every read of its activity, until <see cref="LetGo"/> (CH11 R19).</summary>
    public CannedAccount HoldBack()
    {
        lock (_gate)
        {
            _held ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        return this;
    }

    /// <summary>Lets every answer go that was held back, and holds back no more.</summary>
    public void LetGo()
    {
        lock (_gate)
        {
            _held?.SetResult();
            _held = null;
        }
    }

    public IReadOnlyList<ActivityItem> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    public SourceReference Source(string id) => SourceReference.Of(backend, id);

    public CannedAccount Add(ActivityItem item)
    {
        lock (_gate)
        {
            _items.Add(item);
        }

        return this;
    }

    /// <summary>Puts an item in place of the one at the index: a test that has a backend put an item right.</summary>
    public CannedAccount Replace(int index, ActivityItem item)
    {
        lock (_gate)
        {
            _items[index] = item;
        }

        return this;
    }

    public Movement MovementOf(string id, Direction direction, decimal amount, MovementKind kind = MovementKind.Ordinary, BusinessDate? booked = null, BusinessDate? valued = null, string? currency = null, BookingReference? booking = null) =>
        Movement.Of(
            Source(id),
            direction,
            Money.Of(amount, currency is null ? Currency : Currency.FromCode(currency)),
            booked ?? DefaultDate,
            valued ?? booked ?? DefaultDate,
            kind,
            booking);

    public CannedAccount Credit(string id, decimal amount, MovementKind kind = MovementKind.Ordinary, BusinessDate? booked = null, BusinessDate? valued = null) =>
        Add(MovementOf(id, Direction.Credit, amount, kind, booked, valued));

    public CannedAccount Debit(string id, decimal amount, MovementKind kind = MovementKind.Ordinary, BusinessDate? booked = null, BusinessDate? valued = null) =>
        Add(MovementOf(id, Direction.Debit, amount, kind, booked, valued));

    public CannedAccount Undo(string id, string undoes, BusinessDate? booked = null, BusinessDate? valued = null) =>
        Add(Undoing.Of(Source(id), Source(undoes), booked ?? DefaultDate, valued ?? booked ?? DefaultDate));

    public static IntakePosition PositionAfter(int count) => IntakePosition.Of($"after:{count.ToString(CultureInfo.InvariantCulture)}");

    public async Task<ActivityAnswer> Answer(IntakePosition? position, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        Task? held;
        lock (_gate)
        {
            held = _held?.Task;
        }

        if (held is not null)
        {
            await held.WaitAsync(cancellationToken);
        }

        if (Before is { } before)
        {
            await before(cancellationToken);
        }

        if (Throws is { } error)
        {
            throw error;
        }

        if (Override?.Invoke(position) is { } answer)
        {
            return answer;
        }

        if (Unknown)
        {
            return new ActivityAnswer.UnknownAccount();
        }

        if (Unreachable is { } reason)
        {
            return new ActivityAnswer.Unreachable(reason);
        }

        var items = Items;
        var start = position is null ? 0 : int.Parse(position.Text["after:".Length..], CultureInfo.InvariantCulture);
        var page = items.Skip(start).Take(PageSize).ToList();
        var end = start + page.Count;
        var isLast = end >= items.Count;
        return new ActivityAnswer.Found(ActivityPage.Of(
            page,
            end == 0 ? null : PositionAfter(end),
            isLast,
            isLast ? Balance ?? SumOf(items) : null));
    }

    /// <summary>
    /// What the activity adds up to: each movement with its sign, each undoing taking its movement back. A sum past what
    /// money holds gives zero: a test of such activity is about the item, not the balance.
    /// </summary>
    public Money SumOf(IReadOnlyList<ActivityItem> items)
    {
        var movements = items.OfType<Movement>().GroupBy(movement => movement.Source).ToDictionary(group => group.Key, group => group.First());
        var sum = 0m;
        foreach (var item in items)
        {
            switch (item)
            {
                case Movement movement when movement.Amount.Currency == Currency:
                    sum += movement.Direction == Direction.Credit ? movement.Amount.Amount : -movement.Amount.Amount;
                    break;
                case Undoing undoing when movements.TryGetValue(undoing.Undoes, out var undone) && undone.Amount.Currency == Currency:
                    sum -= undone.Direction == Direction.Credit ? undone.Amount.Amount : -undone.Amount.Amount;
                    break;
            }
        }

        return Money.TryOf(sum, Currency, out var money) ? money : Money.Zero(Currency);
    }
}
