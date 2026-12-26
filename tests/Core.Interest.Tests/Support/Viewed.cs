using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Protection.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>What the tests of the domain code of a view share (PE7 R5): accounts that were read from nowhere, and the view of them.</summary>
internal static class Viewed
{
    public static readonly CustomerNumber Customer = CustomerNumber.Of("C100002");

    public static readonly CustomerName Name = CustomerName.Of("Aroha Ngata");

    /// <summary>An amount, written with its currency, such as <c>NZD 1.64</c>.</summary>
    public static Money MoneyOf(string text) => Money.Of(Number(text), CurrencyOf(text));

    /// <summary>An account that was read from nowhere.</summary>
    /// <param name="balance">Its balance, written with its currency.</param>
    /// <param name="accrued">Its accrued interest, in the same currency.</param>
    /// <param name="state">Its state.</param>
    public static AccountToView Account(string balance, string accrued = "0", AccountState state = AccountState.Open) => new(
        AccountNumber.Of("99-0001-0500023-000"),
        ProductCode.Of("SNZD"),
        state,
        MoneyOf(balance),
        UnroundedAmount.FromCalculation(decimal.Parse(accrued, CultureInfo.InvariantCulture), CurrencyOf(balance)),
        BusinessDate.Of(2026, 11, 9));

    /// <summary>The view of a customer with these accounts, by the rule.</summary>
    public static SingleCustomerView By(IProtectionRule rule, params AccountToView[] accounts) => SingleCustomerView.Of(Customer, CustomerKind.Person, Name, accounts, rule);

    /// <summary>The number of protected deposits, the total, the cover and the excess of a view, as one line.</summary>
    public static string Sums(SingleCustomerView view) =>
        $"{view.ProtectedDeposits}: {view.Total.ToLogText()} = {view.Cover.ToLogText()} + {view.Excess.ToLogText()}";

    private static decimal Number(string text) => decimal.Parse(text.Split(' ')[1], CultureInfo.InvariantCulture);

    private static Currency CurrencyOf(string text) => Currency.FromCode(text.Split(' ')[0]);
}
