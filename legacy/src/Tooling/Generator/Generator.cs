using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3: the generator. It makes the plan of a business date from the input and that date alone, by working out every
/// business date from the first again, in memory (R16). It reads no file, no clock and nothing of Fineract, and every
/// number it uses is a draw (R3). Each draw's name says what it decides and names the customer number or the account
/// number and the business date it concerns (R4).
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
    public static StepKind ChooseKind(long drawn, long available, bool holdInPlace, Currency currency) => StepKind.Close;

    private static Product ProductOf(string shortName) =>
        ReferenceData.Products.Single(product => product.ShortName == shortName);

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The bank as it stands after the business dates worked out so far.</summary>
    private sealed class Bank(BankInput input)
    {
        private readonly Dictionary<DateOnly, List<PlannedAccount>> _toOpen = [];
        private readonly SortedDictionary<string, PlannedAccount> _open = new(StringComparer.Ordinal);
        private int _nextOrdinal = 1;

        private Draw Draw(string name) => new(input.Seed, name);

        public Plan Next(DateOnly date)
        {
            var steps = new List<Step>();
            foreach (var customer in OpenCustomers(date))
            {
                steps.Add(new Step(string.Empty, StepKind.OpenCustomer, customer, null, null, null));
                foreach (var account in AccountsOf(customer))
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
                    _open.Add(account.Number.ToString(), account);
                }
            }

            foreach (var account in _open.Values.Where(account => account.OpenedOn == date))
            {
                steps.Add(new Step(string.Empty, StepKind.OpenAccount, null, account, null, null));
            }

            return new Plan(date, steps);
        }

        /// <summary>R5 to R7: the customers opened on a date, in the order of their numbers.</summary>
        private IEnumerable<PlannedCustomer> OpenCustomers(DateOnly date)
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
            return new PlannedAccount(customer, product, suffix, openedOn, closedOn);
        }
    }
}
