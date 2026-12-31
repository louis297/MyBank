using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// The layer <c>trial-balance</c> (MG5 R31): the balance of each GL account of the control totals against the core's trial balance as the books stand. Which GL
/// account is which it knows from the core and from the settings, and from nothing of the mapping. A balance of the core is taken on the side that the control
/// total names, so one that lies on the other side is below zero.
/// </summary>
internal static class TrialBalanceLayer
{
    public static Layer Of(Package package, LoadedCore core)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(core);
        var its = new Sides(package, core);
        return new Layer
        {
            Name = "trial-balance",
            FirstSide = "control-totals",
            Figures =
            [
                .. its.GlAccounts().OrderBy(figure => figure.Keys, StringComparer.Ordinal),
                .. its.InEachCurrency(its.Deposits),
                .. its.InEachCurrency(currency => new Figure("left-out", currency, package.Cleansing["CR3"].Sum(currency), [], its.LeftOut(currency))),
                .. its.TransitAccounts().OrderBy(figure => figure.Keys, StringComparer.Ordinal),
                .. its.InEachCurrency(currency => its.OfOneSide("debits", currency, total => total.Debits, balance => balance.DebitBalances)),
                .. its.InEachCurrency(currency => its.OfOneSide("credits", currency, total => total.Credits, balance => balance.CreditBalances)),
            ],
        };
    }

    /// <summary>The two sides of the figures of one layer.</summary>
    private sealed class Sides
    {
        private readonly Package _package;
        private readonly LoadedCore _core;
        private readonly IReadOnlyList<string> _currencies;
        private readonly Dictionary<string, TrialBalanceRow> _rows;
        private readonly HashSet<string> _named;
        private readonly HashSet<string> _transit;

        /// <summary>The opening accrued interest that stands on each GL account that a product of the core names for its interest.</summary>
        private readonly Dictionary<string, decimal> _interest = [];

        public Sides(Package package, LoadedCore core)
        {
            (_package, _core) = (package, core);
            _currencies = [.. package.Totals.TrialBalance.Select(total => total.Currency).Order(StringComparer.Ordinal)];
            _rows = core.TrialBalance.Currencies.SelectMany(currency => currency.Rows).ToDictionary(row => row.Number.Value);
            _named = [.. package.Totals.GlBalances.Select(total => total.GlAccountNumber)];
            _transit = [.. core.TransitAccounts.Values.Select(number => number.Value)];
            foreach (var (product, glAccounts) in core.InterestGlAccounts)
            {
                var posted = core.Accounts.Where(account => account.Product == product).Sum(account => account.OpeningAccruedInterest?.Posted.Amount ?? 0);
                foreach (var glAccount in new[] { glAccounts.Expense.Value, glAccounts.Payable.Value })
                {
                    _interest[glAccount] = _interest.GetValueOrDefault(glAccount) + posted;
                }
            }
        }

        public IEnumerable<Figure> InEachCurrency(Func<string, Figure> figure) => _currencies.Select(figure);

        /// <summary>Each GL account that the control totals name or a product names for its interest, and that no account stands under.</summary>
        public IEnumerable<Figure> GlAccounts()
        {
            var named = _package.Totals.GlBalances.Select(total => (Number: total.GlAccountNumber, total.Side, total.Amount));
            var others = _interest.Keys
                .Where(number => !_named.Contains(number) && _rows.TryGetValue(number, out var row) && _currencies.Contains(row.Content.Currency.Code))
                .Select(number => (Number: number, Side: Word(_rows[number].BalanceSide), Amount: 0m));
            foreach (var (number, side, amount) in named.Concat(others))
            {
                var row = _rows.GetValueOrDefault(number);
                if (row is { Content.HasSubledger: true })
                {
                    continue;
                }

                StatedChange[] stated = _interest.TryGetValue(number, out var interest) ? [new StatedChange(StatedChange.OpeningAccruedInterest, interest)] : [];
                yield return new Figure("gl", $"{number} {side}", amount, stated, row is null ? null : Word(row.BalanceSide) == side ? row.Balance.Amount : -row.Balance.Amount);
            }
        }

        /// <summary>What CR3 left out is missing from the customer deposits, and stands on a GL account of its own: the two together are the legacy bank's deposits.</summary>
        public Figure Deposits(string currency)
        {
            var under = RowsOf(currency).Where(row => row.Content.HasSubledger).ToList();
            var first = _package.Totals.GlBalances.Where(total => under.Exists(row => row.Number.Value == total.GlAccountNumber)).Sum(total => total.Amount);
            return new Figure("deposits", currency, first, [], under.Sum(row => row.Balance.Amount) + LeftOut(currency));
        }

        /// <summary>What stands on the GL accounts of a currency that nothing here knows.</summary>
        public decimal LeftOut(string currency) => RowsOf(currency)
            .Where(row => !row.Content.HasSubledger && !_named.Contains(row.Number.Value) && !_transit.Contains(row.Number.Value) && !_interest.ContainsKey(row.Number.Value))
            .Sum(row => row.Balance.Amount);

        public IEnumerable<Figure> TransitAccounts() => _core.TransitAccounts
            .Where(transit => _currencies.Contains(transit.Key.Code))
            .Select(transit => new Figure("transit", $"{transit.Key.Code} {transit.Value}", 0, [], _rows.GetValueOrDefault(transit.Value.Value)?.Balance.Amount));

        /// <summary>The balances that stand on one side of the trial balance, each with its own sign: as the control report adds them up (LG5 R14).</summary>
        public Figure OfOneSide(string name, string currency, Func<TrialBalanceTotal, decimal> total, Func<CurrencyTrialBalance, Money> balances) => new(
            name,
            currency,
            total(_package.Totals.TrialBalance.Single(its => its.Currency == currency)),
            [new StatedChange(StatedChange.OpeningAccruedInterest, _core.Accounts.Where(account => account.Currency.Code == currency).Sum(account => account.OpeningAccruedInterest?.Posted.Amount ?? 0))],
            Of(currency) is { } its ? balances(its).Amount : null);

        private IEnumerable<TrialBalanceRow> RowsOf(string currency) => Of(currency)?.Rows ?? [];

        private CurrencyTrialBalance? Of(string currency) => _core.TrialBalance.Currencies.SingleOrDefault(its => its.Currency.Code == currency);

        private static string Word(Side side) => side == Side.Debit ? "debit" : "credit";
    }
}
