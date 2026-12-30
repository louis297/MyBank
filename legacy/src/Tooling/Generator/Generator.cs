using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3: the generator. It makes the plan of a business date from the input and that date alone, by working out every
/// business date from the first again, in memory (R16). It reads no file, no clock and nothing of Fineract, and every
/// number it uses is a draw (R3). Each draw's name says what it decides and names the customer number or the account
/// number and the business date it concerns (R4). For an input with dirty data the plan holds what MG6 R9 to R20 add.
/// </summary>
public static class Generator
{
    /// <summary>R6: the corporate customers, whatever the seed and the size.</summary>
    public static IReadOnlyList<string> CorporateNames { get; } =
        ["Demo Corporate 1 Limited", "Demo Corporate 2 Limited", "Demo Corporate 3 Limited"];

    private static readonly Product Snzd = ProductOf("SNZD");
    private static readonly Product Susd = ProductOf("SUSD");
    private static readonly Product Cnzd = ProductOf("CNZD");
    private static readonly Product Cusd = ProductOf("CUSD");

    /// <summary>The plans of the bank, one for each business date from the first on, one after the other.</summary>
    public static IEnumerable<Plan> Plans(BankInput input)
    {
        var bank = new Bank(input);
        for (var date = input.FirstBusinessDate; ; date = date.AddDays(1))
        {
            yield return bank.Next(date);
        }
    }

    /// <summary>The plan of one business date. A date before the first is refused.</summary>
    public static Plan PlanOf(BankInput input, DateOnly date)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(date, input.FirstBusinessDate);
        return Plans(input).First(plan => plan.Date == date);
    }

    /// <summary>
    /// R12: the kind of a transaction from its draw from 0 to 9: 0 to 4 a deposit, 5 to 8 a withdrawal, 9 a hold. A
    /// withdrawal with a planned available of zero becomes a deposit; so does a hold when a hold is in place, or when
    /// the planned available is below 1.00. <paramref name="available"/> is in minor units of <paramref name="currency"/>.
    /// </summary>
    public static StepKind ChooseKind(long drawn, long available, bool holdInPlace, Currency currency) => drawn switch
    {
        <= 4 => StepKind.Deposit,
        <= 8 => available > 0 ? StepKind.Withdrawal : StepKind.Deposit,
        _ => !holdInPlace && available >= PlanAmount.MinorUnits(currency, 1) ? StepKind.Hold : StepKind.Deposit,
    };

    private static Product ProductOf(string shortName) =>
        ReferenceData.Products.Single(product => product.ShortName == shortName);

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>R12's table, in whole units of the account's currency: ordinary, then corporate.</summary>
    private static class Limits
    {
        public const long FirstDeposit = 50;
        public const long FirstDepositMost = 5_000;
        public const long CorporateFirstDeposit = 250_000;
        public static readonly (long Ordinary, long Corporate) DepositLeast = (1, 100);
        public static readonly (long Ordinary, long Corporate) DepositMost = (5_000, 50_000);
        public static readonly (long Ordinary, long Corporate) WithdrawalMost = (2_000, 50_000);
        public static readonly (long Ordinary, long Corporate) HoldMost = (500, 10_000);
    }

    /// <summary>MG6 R10: the rate of <c>SNZD</c> from its change on, in percent a year: 0.012% a day.</summary>
    public const decimal NewRate = 4.38m;

    /// <summary>MG6 R10: the business date whose plan changes the rate, in a bank with dirty data: the fifteenth day after the first.</summary>
    public static DateOnly RateChangesOn(BankInput input) => input.FirstBusinessDate.AddDays(15);

    /// <summary>A hold in place: its amount, the date it is released on, and its reference.</summary>
    private sealed record HoldInPlace(PlanAmount Amount, DateOnly ReleaseOn, string Reference);

    /// <summary>An account that is open, with its planned balance and the hold in place (R11).</summary>
    private sealed class Live(PlannedAccount account)
    {
        public PlannedAccount Account { get; } = account;

        public long Balance { get; set; }

        public HoldInPlace? Hold { get; set; }

        /// <summary>MG6 R13, R14: paid out and closed, or blocked: the account has no business any more.</summary>
        public bool Ended { get; set; }

        public long Available => Balance - (Hold?.Amount.Minor ?? 0);

        /// <summary>
        /// MG6 R16, R17: the steps that moved the balance or the hold, each with the available it left. The last is what
        /// stands now.
        /// </summary>
        private readonly List<(DateOnly Date, Step Step, long Available)> _moved = [];

        public void Moved(DateOnly date, Step step) => _moved.Add((date, step, Available));

        /// <summary>
        /// MG6 R16: the latest deposit or withdrawal of a date up to <paramref name="until"/> that can be undone. A
        /// withdrawal always can. A deposit can when what it brought is still there at every step since.
        /// </summary>
        public Step? Undoable(DateOnly until)
        {
            var since = long.MaxValue;
            for (var index = _moved.Count - 1; index >= 0; index--)
            {
                var (date, step, available) = _moved[index];
                since = Math.Min(since, available);
                if (date <= until && (step.Kind == StepKind.Withdrawal || (step.Kind == StepKind.Deposit && step.Amount!.Minor <= since)))
                {
                    return step;
                }
            }

            return null;
        }

        /// <summary>MG6 R17: the lowest available from a day to now: what stood at its end, and what each step since left.</summary>
        public long LowestSince(DateOnly day) =>
            _moved.Where(moved => moved.Date >= day).Append(_moved.Last(moved => moved.Date <= day)).Min(moved => moved.Available);
    }

    /// <summary>The bank as it stands after the business dates worked out so far.</summary>
    private sealed class Bank(BankInput input)
    {
        private readonly Dictionary<DateOnly, List<PlannedAccount>> _toOpen = [];
        private readonly SortedDictionary<string, Live> _open = new(StringComparer.Ordinal);
        private readonly HashSet<int> _bases = [];
        private readonly List<PlannedCustomer> _persons = [];
        private readonly HashSet<string> _otherSpellingTaken = [];
        private int _nextOrdinal = 1;

        private Draw Draw(string name) => new(input.Seed, name);

        public Plan Next(DateOnly date)
        {
            var steps = new List<Step>();

            void Add(
                StepKind kind, PlannedCustomer? customer, PlannedAccount? account, PlanAmount? amount = null, string? hold = null, DateOnly? dated = null, string? taxNumber = null, AccountBlock? block = null, Step? undoes = null) =>
                steps.Add(new Step(Plan.Reference(date, steps.Count + 1), kind, customer, account, amount, hold) { Dated = dated, TaxNumber = taxNumber, Block = block, Undoes = undoes });

            // MG6 R10: first of all, so that the accounts of the date are opened under the new rate.
            if (input.DirtyData && date == RateChangesOn(input))
            {
                steps.Add(new Step(Plan.Reference(date, 1), StepKind.ChangeRate, null, null, null, null) { NewRate = (Snzd, NewRate) });
            }

            var customers = OpenCustomers(date).ToList();
            foreach (var customer in customers)
            {
                var accounts = AccountsOf(customer).ToList();
                Add(StepKind.OpenCustomer, customer, null, dated: accounts.Select(account => DayOf(account)).FirstOrDefault(day => day is not null));
                foreach (var account in accounts)
                {
                    if (!_toOpen.TryGetValue(account.OpenedOn, out var list))
                    {
                        _toOpen[account.OpenedOn] = list = [];
                    }

                    list.Add(account);
                }
            }

            if (_toOpen.Remove(date, out var opening))
            {
                foreach (var account in opening)
                {
                    _open.Add(account.Number.ToString(), new Live(account));
                }
            }

            var done = new List<string>();
            foreach (var (number, live) in _open)
            {
                var account = live.Account;
                if (account.Fate is Fate.NeverActivated)
                {
                    Add(StepKind.ApplyAccount, null, account);
                    done.Add(number);
                    continue;
                }

                if (live.Ended)
                {
                    if (account.Fate is Fate.Closed { InterestOn: { } interestOn } && interestOn == date)
                    {
                        Add(StepKind.PostInterest, null, account);
                        done.Add(number);
                    }

                    continue;
                }

                if (account.OpenedOn == date)
                {
                    Add(StepKind.OpenAccount, null, account, dated: DayOf(account));
                }

                if (live.Hold is { } held && held.ReleaseOn == date)
                {
                    Add(StepKind.Release, null, account, held.Amount, held.Reference);
                    live.Hold = null;
                    live.Moved(date, steps[^1]);
                }

                if (account.InUse)
                {
                    foreach (var (kind, amount, releaseOn) in Business(live, date))
                    {
                        Add(kind, null, account, amount, dated: DayOf(account));
                        if (kind == StepKind.Hold)
                        {
                            live.Hold = new HoldInPlace(amount, releaseOn!.Value, steps[^1].Reference);
                        }

                        live.Moved(date, steps[^1]);
                    }
                }
                else if (account.ClosedOn == date)
                {
                    Add(StepKind.Close, null, account);
                    done.Add(number);
                }

                // MG6 R13 to R17: what the fate of an account adds on a date comes after its other steps.
                switch (account.Fate)
                {
                    case Fate.Undone undone when undone.On == date && live.Undoable(date.AddDays(-2)) is { } undoes:
                        Add(StepKind.Undo, null, account, undoes.Amount, undoes: undoes);
                        live.Balance += undoes.Kind == StepKind.Deposit ? -undoes.Amount!.Minor : undoes.Amount!.Minor;
                        break;
                    case Fate.BackDated backDated when backDated.On == date:
                        var (backKind, backAmount) = BackDated(live, backDated.Day);
                        Add(backKind, null, account, backAmount, dated: backDated.Day);
                        live.Balance += backKind == StepKind.Deposit ? backAmount.Minor : -backAmount.Minor;
                        break;
                    case Fate.Closed closing when closing.On == date:
                        Add(StepKind.ClosePaid, null, account);
                        live.Ended = true;
                        break;
                    case Fate.Blocked blocking when blocking.On == date:
                        Add(StepKind.Block, null, account, block: blocking.Block);
                        live.Ended = true;
                        break;
                }
            }

            foreach (var number in done)
            {
                _open.Remove(number);
            }

            // MG6 R8: the tax numbers come last, so that no other step changes its place or its reference.
            foreach (var customer in customers.Where(customer => customer.TaxNumberText is not null))
            {
                Add(StepKind.TaxNumber, customer, null, taxNumber: customer.TaxNumberText);
            }

            return new Plan(date, steps);
        }

        /// <summary>MG6 R12: the day long before the first business date that every step of a long unused account carries.</summary>
        private static DateOnly? DayOf(PlannedAccount account) => account.Fate is Fate.LongUnused unused ? unused.Day : null;

        /// <summary>
        /// R12, R13: the transactions of an account in use on a date, in the order they are drawn. Each moves the
        /// planned balance as it is drawn, so the next is drawn against what the one before left.
        /// </summary>
        private IEnumerable<(StepKind Kind, PlanAmount Amount, DateOnly? ReleaseOn)> Business(Live live, DateOnly date)
        {
            var account = live.Account;
            var currency = account.Currency;
            var number = account.Number.ToString();
            long Units(long whole) => PlanAmount.MinorUnits(currency, whole);

            int count;
            if (!account.Corporate)
            {
                if (account.OpenedOn == date)
                {
                    var first = Draw($"first-deposit/{number}").Between(Units(Limits.FirstDeposit), Units(Limits.FirstDepositMost));
                    live.Balance += first;
                    yield return (StepKind.Deposit, new PlanAmount(first, currency), null);
                    yield break;
                }

                if (account.Fate is Fate.LongUnused)
                {
                    yield break;
                }

                count = Draw($"business/{number}/{Text(date)}").OneIn(5) ? 1 : 0;
            }
            else
            {
                if (account.OpenedOn == date)
                {
                    var first = Units(Limits.CorporateFirstDeposit);
                    live.Balance += first;
                    yield return (StepKind.Deposit, new PlanAmount(first, currency), null);
                }

                count = (int)Draw($"transactions/{number}/{Text(date)}").Between(0, 4);
            }

            long Pick((long Ordinary, long Corporate) pair) => account.Corporate ? pair.Corporate : pair.Ordinary;

            for (var index = 1; index <= count; index++)
            {
                var name = $"{number}/{Text(date)}/{index}";

                // MG6 R13: Fineract closes no account with a hold in place, so an account that will be closed gets none.
                var kind = ChooseKind(Draw($"kind/{name}").Between(0, 9), live.Available, live.Hold is not null || account.Fate is Fate.Closed, currency);
                var amount = Draw($"amount/{name}");
                switch (kind)
                {
                    case StepKind.Deposit:
                        var deposit = amount.Between(Units(Pick(Limits.DepositLeast)), Units(Pick(Limits.DepositMost)));
                        live.Balance += deposit;
                        yield return (kind, new PlanAmount(deposit, currency), null);
                        break;
                    case StepKind.Withdrawal:
                        var withdrawal = amount.Between(1, Math.Min(live.Available, Units(Pick(Limits.WithdrawalMost))));
                        live.Balance -= withdrawal;
                        yield return (kind, new PlanAmount(withdrawal, currency), null);
                        break;
                    default:
                        var hold = amount.Between(Units(1), Math.Min(live.Available, Units(Pick(Limits.HoldMost))));
                        var releaseOn = date.AddDays((int)Draw($"release-delay/{name}").Between(1, 7));
                        yield return (kind, new PlanAmount(hold, currency), releaseOn);
                        break;
                }
            }
        }

        /// <summary>
        /// MG6 R7: the number of a base that is drawn for the customer. When the base has no number, or an earlier
        /// customer has it, it is drawn again under the next name.
        /// </summary>
        private TaxNumber TaxNumberOf(string customer)
        {
            for (var attempt = 1; ; attempt++)
            {
                var @base = (int)Draw($"tax-number/{customer}/{attempt}").Between(TaxNumber.LeastBase, TaxNumber.MostBase);
                if (TaxNumber.Make(@base) is { } number && _bases.Add(@base))
                {
                    return number;
                }
            }
        }

        /// <summary>
        /// R5 to R7, and MG6 R7, R18 and R19: the customers opened on a date, in the order of their numbers, each with its
        /// tax number. In a bank with dirty data an ordinary customer may be a second number, and may hold another text.
        /// </summary>
        private IEnumerable<PlannedCustomer> OpenCustomers(DateOnly date)
        {
            foreach (var named in NamedCustomers(date))
            {
                var ordinary = input.DirtyData && named.Kind == CustomerKind.Person;
                if (ordinary && date > input.FirstBusinessDate && Draw($"second-number/{named.Number}").OneIn(8))
                {
                    yield return SecondNumber(named);
                    continue;
                }

                var customer = named with { TaxNumber = TaxNumberOf(named.Number), TaxNumberForm = ordinary ? FormOf(named.Number) : TaxNumberForm.Digits };
                if (ordinary)
                {
                    _persons.Add(customer);
                }

                yield return customer;
            }
        }

        /// <summary>MG6 R19: what the legacy bank holds of an ordinary customer's tax number, by one draw from 1 to 100.</summary>
        private TaxNumberForm FormOf(string customer) => Draw($"tax-number-form/{customer}").Between(1, 100) switch
        {
            <= 5 => TaxNumberForm.None,
            <= 8 => TaxNumberForm.Fails,
            <= 16 => TaxNumberForm.Spelled,
            <= 18 => TaxNumberForm.Text,
            _ => TaxNumberForm.Digits,
        };

        /// <summary>
        /// MG6 R18: a second number of a person the bank has. In the first form it holds the same tax number in the other
        /// spelling. In the second its names are in capital letters and it holds none: also when the first customer
        /// holds no such number, and when an earlier second number took the other spelling, which Fineract takes once.
        /// </summary>
        private PlannedCustomer SecondNumber(PlannedCustomer named)
        {
            var first = _persons[(int)Draw($"second-number-of/{named.Number}").Between(0, _persons.Count - 1)];
            var other = first.TaxNumberForm switch
            {
                TaxNumberForm.Digits => TaxNumberForm.Spelled,
                TaxNumberForm.Spelled => TaxNumberForm.Digits,
                _ => TaxNumberForm.None,
            };
            if (Draw($"second-number-form/{named.Number}").OneIn(2) && other != TaxNumberForm.None && _otherSpellingTaken.Add(first.Number))
            {
                return PlannedCustomer.Person(named.Ordinal, first.GivenName!, first.FamilyName!, named.OpenedOn) with
                {
                    TaxNumber = first.TaxNumber, TaxNumberForm = other, SecondNumberOf = first,
                };
            }

            return PlannedCustomer.Person(named.Ordinal, first.GivenName!.ToUpperInvariant(), first.FamilyName!.ToUpperInvariant(), named.OpenedOn) with
            {
                TaxNumberForm = TaxNumberForm.None, SecondNumberOf = first,
            };
        }

        private IEnumerable<PlannedCustomer> NamedCustomers(DateOnly date)
        {
            if (date == input.FirstBusinessDate)
            {
                foreach (var name in CorporateNames)
                {
                    yield return PlannedCustomer.Entity(_nextOrdinal++, name, date);
                }
            }

            var count = date == input.FirstBusinessDate
                ? input.Customers
                : (int)Draw($"customers/{Text(date)}").Between(0, Math.Max(1, input.Customers / 50));
            for (var index = 0; index < count; index++)
            {
                var number = "C" + _nextOrdinal.ToString("D6", CultureInfo.InvariantCulture);
                var given = Names.Given[(int)Draw($"given-name/{number}").Between(0, Names.Given.Count - 1)];
                var family = Names.Family[(int)Draw($"family-name/{number}").Between(0, Names.Family.Count - 1)];
                yield return PlannedCustomer.Person(_nextOrdinal++, given, family, date);
            }
        }

        /// <summary>R6, R8: the accounts of a customer, with the dates they are opened on.</summary>
        private IEnumerable<PlannedAccount> AccountsOf(PlannedCustomer customer)
        {
            if (customer.Kind == CustomerKind.Entity)
            {
                yield return new PlannedAccount(customer, Cnzd, 0, customer.OpenedOn, null);
                yield return new PlannedAccount(customer, Cusd, 1, customer.OpenedOn, null);
                yield break;
            }

            yield return Ordinary(customer, Snzd, 0, customer.OpenedOn);
            if (Draw($"second-account/{customer.Number}").OneIn(5))
            {
                var delay = (int)Draw($"second-account-delay/{customer.Number}").Between(0, 13);
                yield return Ordinary(customer, Susd, 1, customer.OpenedOn.AddDays(delay));
            }
        }

        /// <summary>R8: an ordinary account is unused with one chance in 10, and then closed 7 to 27 dates after it opens.</summary>
        private PlannedAccount Ordinary(PlannedCustomer customer, Product product, int suffix, DateOnly openedOn)
        {
            var number = AccountNumber.Make(customer.Serial, suffix)!.ToString();
            DateOnly? closedOn = Draw($"unused/{number}").OneIn(10)
                ? openedOn.AddDays((int)Draw($"closing-delay/{number}").Between(7, 27))
                : null;
            var account = new PlannedAccount(customer, product, suffix, openedOn, closedOn);
            return account.InUse && input.DirtyData ? account with { Fate = FateOf(account) } : account;
        }

        /// <summary>
        /// MG6 R11: the fate of an ordinary account in use, by one draw from 1 to 100 and the table of R11. A draw whose
        /// rule does not hold for the account gives none.
        /// </summary>
        private Fate FateOf(PlannedAccount account)
        {
            var number = account.Number.ToString();
            return Draw($"fate/{number}").Between(1, 100) switch
            {
                // R12: only the first account of a customer of the first business date.
                <= 2 when account.Product == Snzd && account.Customer.OpenedOn == input.FirstBusinessDate =>
                    new Fate.LongUnused(input.FirstBusinessDate.AddDays(-(int)Draw($"long-unused/{number}").Between(300, 600))),
                >= 3 and <= 5 => Closed(number, account.OpenedOn.AddDays((int)Draw($"paid-out/{number}").Between(5, 20))),
                >= 6 and <= 8 => new Fate.Blocked(
                    account.OpenedOn.AddDays((int)Draw($"blocked/{number}").Between(3, 20)),
                    AccountBlock.Three[(int)Draw($"block-word/{number}").Between(0, 2)]),
                9 => new Fate.NeverActivated(),
                >= 10 and <= 13 => new Fate.Undone(account.OpenedOn.AddDays((int)Draw($"undone/{number}").Between(8, 25))),
                >= 14 and <= 17 => BackDated(number, account.OpenedOn, (int)Draw($"back-dated/{number}").Between(8, 25)),
                _ => Fate.None,
            };
        }

        /// <summary>MG6 R17: on the date so many after the opening, one more transaction, dated a day from the opening to the one before.</summary>
        private Fate.BackDated BackDated(string number, DateOnly openedOn, int after)
        {
            var on = openedOn.AddDays(after);
            return new Fate.BackDated(on, on.AddDays(-(int)Draw($"back-dated-by/{number}").Between(1, after)));
        }

        /// <summary>
        /// MG6 R17: the deposit or the withdrawal that is dated <paramref name="day"/>. A withdrawal takes no more than
        /// what was available at every step since then, and becomes a deposit when that is nothing.
        /// </summary>
        private (StepKind Kind, PlanAmount Amount) BackDated(Live live, DateOnly day)
        {
            var currency = live.Account.Currency;
            var number = live.Account.Number.ToString();
            var amount = Draw($"back-dated-amount/{number}");
            var lowest = live.LowestSince(day);
            return Draw($"back-dated-withdrawal/{number}").OneIn(2) && lowest > 0
                ? (StepKind.Withdrawal, new PlanAmount(amount.Between(1, Math.Min(lowest, PlanAmount.MinorUnits(currency, Limits.WithdrawalMost.Ordinary))), currency))
                : (StepKind.Deposit, new PlanAmount(
                    amount.Between(PlanAmount.MinorUnits(currency, Limits.DepositLeast.Ordinary), PlanAmount.MinorUnits(currency, Limits.DepositMost.Ordinary)), currency));
        }

        /// <summary>MG6 R13: closed on a date and, with one chance in 2, asked for its interest on the first day of the next calendar month.</summary>
        private Fate.Closed Closed(string number, DateOnly on) =>
            new(on, Draw($"interest-after-closing/{number}").OneIn(2) ? new DateOnly(on.Year, on.Month, 1).AddMonths(1) : null);
    }
}
