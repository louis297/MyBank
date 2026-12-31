using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Tests.Support;

/// <summary>
/// What a core gives that took a package on whole, worked out by the tests and with no database: each customer and each account as the package has it, and the trial
/// balance that the opening postings and the accrual postings make.
/// </summary>
internal static class CoreThatHolds
{
    /// <summary>What a load leaves on the GL accounts of the small package's core.</summary>
    /// <param name="package">The package.</param>
    /// <param name="alsoPosted">Lines of the test's own: a GL account, and what it is debited, or credited when it is below zero.</param>
    public static LoadedCore Of(Package package, params (string GlAccount, decimal Debit)[] alsoPosted)
    {
        ArgumentNullException.ThrowIfNull(package);
        var accounts = package.Accounts.Select(Account).ToList();
        var lines = new List<(string GlAccount, decimal Debit)>(alsoPosted);
        void Post(string debited, string credited, decimal amount) => lines.AddRange([(debited, amount), (credited, -amount)]);
        foreach (var account in accounts)
        {
            Post($"1090-{account.Currency}", $"2010-{account.Currency}", account.Balance.Amount);
            Post($"5010-{account.Currency}", $"2020-{account.Currency}", account.OpeningAccruedInterest?.Posted.Amount ?? 0);
        }

        foreach (var balance in package.GlBalances)
        {
            var transit = $"1090-{balance.Balance.Currency}";
            var (debited, credited) = balance.Type.RaisedBy() == Side.Debit ? (balance.GlAccount.Value, transit) : (transit, balance.GlAccount.Value);
            Post(debited, credited, balance.Balance.Amount);
        }

        return new LoadedCore
        {
            Customers = [.. package.Customers.Select(customer => new CoreCustomer(customer.Customer.Number, customer.Customer.Content, customer.TaxData))],
            Accounts = accounts,
            TrialBalance = TrialBalance.Of(Currencies.Select(currency => CurrencyTrialBalance.Of(currency, Chart.Select(its => Row(its.Kind, its.Type, currency, lines))))),
            InterestGlAccounts = package.Products.ToDictionary(
                product => product.Code, product => new InterestGlAccounts(GlAccountNumber.Of($"5010-{product.Currency}"), GlAccountNumber.Of($"2020-{product.Currency}"))),
            TransitAccounts = Currencies.ToDictionary(currency => currency, currency => GlAccountNumber.Of($"1090-{currency}")),
        };
    }

    private static readonly IReadOnlyList<Currency> Currencies = [Currency.FromCode("NZD"), Currency.FromCode("USD")];

    private static readonly IReadOnlyList<(string Kind, GlAccountType Type)> Chart =
    [
        ("1010", GlAccountType.Asset), ("1090", GlAccountType.Asset), ("2010", GlAccountType.Liability), ("2020", GlAccountType.Liability), ("2030", GlAccountType.Liability),
        ("2040", GlAccountType.Liability), ("5010", GlAccountType.Expense),
    ];

    private static TrialBalanceRow Row(string kind, GlAccountType type, Currency currency, IEnumerable<(string GlAccount, decimal Debit)> lines)
    {
        var number = $"{kind}-{currency}";
        var its = lines.Where(line => line.GlAccount == number).Select(line => line.Debit).ToList();
        return new TrialBalanceRow(
            GlAccountNumber.Of(number),
            new GlAccountContent(GlAccountName.Of(number), type, currency, kind == "2010"),
            Money.Of(its.Where(debit => debit > 0).Sum(), currency),
            Money.Of(-its.Where(debit => debit < 0).Sum(), currency));
    }

    private static CoreAccount Account(AccountWithInterest its) => new()
    {
        Number = its.Account.Number,
        Customer = its.Account.Customer,
        Product = its.Account.Product,
        FirstOpenedOn = its.Account.FirstOpenedOn,
        UnusedSince = its.Account.UnusedSince,
        Balance = its.Account.Balance,
        OnHold = its.Account.OnHold,
        State = AccountState.Open,
        Holds = its.Account.Holds,
        Freeze = its.Account.Freeze,
        OpeningAccruedInterest = new CoreInterest(its.OpeningAccruedInterest, its.OpeningAccruedInterest.Round(RoundingMode.HalfAwayFromZero)),
    };
}
