using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Packages;

/// <summary>
/// The one reader of a package (MG5 R5 to R8), with the two rules that the core is composed with. It writes nothing, and finds before the first page is asked for
/// what the core would refuse page by page.
/// </summary>
internal sealed class PackageReading(IAccountNumberRule accountNumbers, ITaxRule tax)
{
    /// <summary>The first amount with 16 digits before the point, which no amount of the core holds.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    /// <summary>The words of the types of a GL account in a package (MG9 R14).</summary>
    private static readonly Dictionary<string, GlAccountType> Types = new(StringComparer.Ordinal)
    {
        ["asset"] = GlAccountType.Asset,
        ["liability"] = GlAccountType.Liability,
        ["equity"] = GlAccountType.Equity,
        ["income"] = GlAccountType.Income,
        ["expense"] = GlAccountType.Expense,
    };

    /// <summary>Reads a package whole. Throws <see cref="PackageRefused"/> at the first thing that is not as the form says, or that the core would not take.</summary>
    /// <param name="folder">The folder of the package.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    public async Task<Package> Read(string folder, CancellationToken cancellationToken)
    {
        var lines = await PackageLines.Read(folder, cancellationToken);
        var (control, asAt) = (lines.Control, BusinessDate.FromDateOnly(lines.Control.AsAt));
        var batch = BatchNumber.TryOf(control.BatchNumber, out var number) ? number : throw control.At.Refused("batchNumber", "it is no batch number.");
        var customers = lines.Customers.Select(line => Customer(line, asAt.AddDays(1))).ToList();
        var products = lines.Products.Select(Product).ToList();
        return new Package
        {
            Name = lines.Name,
            Batch = batch,
            AsAt = asAt,
            Extract = control.Extract,
            ControlReport = control.ControlReport,
            Totals = control.Totals,
            Cleansing = lines.Cleansing,
            Customers = customers,
            Accounts = Accounts(lines, asAt, customers, products),
            GlBalances = [.. lines.GlBalances.Select(GlBalance)],
            Products = products,
        };
    }

    private PackageCustomer Customer(CustomerLine line, BusinessDate loadedOn)
    {
        var number = CustomerNumberOf(line.At, line.CustomerNumber);
        if (number.IsInTheRangeOfTheCore)
        {
            throw line.At.Refused("customerNumber", "it is in the range from which the core issues.");
        }

        if (!CustomerKinds.TryOf(line.Kind, out var kind))
        {
            throw line.At.Refused("kind", "it is no kind of a customer.");
        }

        var name = CustomerName.TryOf(line.Name, out var its) ? its : throw line.At.Refused("name", "it is no name that the core takes.");
        return new PackageCustomer(new CustomerToTakeOn(number, new CustomerContent(kind, name)), line.TaxData is { } taxData ? TaxDataOf(line.At, kind, taxData, loadedOn) : null);
    }

    private TaxData TaxDataOf(Place at, CustomerKind kind, TaxDataMembers members, BusinessDate loadedOn)
    {
        var number = tax.Read(members.TaxNumber) ?? throw at.Refused("taxData.taxNumber", "it is no tax number.");
        var chosen = members.ChosenRate is not { } value ? null : TaxRate.TryOf(value, out var rate) ? rate : throw at.Refused("taxData.chosenRate", "it is no tax rate.");
        var taxData = new TaxData(number, chosen, members.Exempt);
        return tax.ReasonToRefuse(kind, taxData, loadedOn) is { } reason ? throw at.Refused("taxData", $"the tax rule refuses it: {reason}.") : taxData;
    }

    private static PackageProduct Product(ProductLine line) => new(
        ProductCodeOf(line.At, line.ProductCode),
        CurrencyOf(line.At, line.Currency),
        line.Rate is not { } value ? null : AnnualRate.TryOf(value, out var rate) ? rate : throw line.At.Refused("rate", "it is no annual rate."));

    private static PackageGlBalance GlBalance(GlBalanceLine line)
    {
        var number = GlAccountNumber.TryOf(line.GlAccountNumber, out var its) ? its : throw line.At.Refused("glAccountNumber", "it is no GL account number.");
        var type = Types.TryGetValue(line.Type, out var known) ? known : throw line.At.Refused("type", $"it is none of {string.Join(", ", Types.Keys)}.");
        var balance = MoneyOf(line.At, "balance", line.Balance, CurrencyOf(line.At, line.Currency));
        return balance == Money.Zero(balance.Currency)
            ? throw line.At.Refused("balance", "it is zero, and a GL account that brings nothing has no record.")
            : new PackageGlBalance(number, type, balance);
    }

    /// <summary>The accounts, each held to its customer and to its product, and the products to the accounts: none is there that no account names.</summary>
    private List<AccountWithInterest> Accounts(PackageLines lines, BusinessDate asAt, IReadOnlyList<PackageCustomer> customers, IReadOnlyList<PackageProduct> products)
    {
        var known = customers.Select(customer => customer.Customer.Number).ToHashSet();
        var byCode = products.ToDictionary(product => product.Code);
        var accounts = lines.Accounts.Select(line => Account(line, asAt, known, byCode)).ToList();
        var named = accounts.Select(account => account.Account.Product).ToHashSet();
        return products.Zip(lines.Products).FirstOrDefault(product => !named.Contains(product.First.Code)) is { Second: { } unnamed }
            ? throw unnamed.At.Refused("productCode", $"no account of {PackageFile.Accounts} names it.")
            : accounts;
    }

    private AccountWithInterest Account(AccountLine line, BusinessDate asAt, HashSet<CustomerNumber> customers, Dictionary<ProductCode, PackageProduct> products)
    {
        var at = line.At;
        var number = accountNumbers.Read(line.AccountNumber) ?? throw at.Refused("accountNumber", "the account number rule reads no account number.");
        if (accountNumbers.IsOfItsSerials(number))
        {
            throw at.Refused("accountNumber", "it is of the serials from which the core issues.");
        }

        var customer = CustomerNumberOf(at, line.CustomerNumber);
        if (!customers.Contains(customer))
        {
            throw at.Refused("customerNumber", $"no line of {PackageFile.Customers} has it.");
        }

        if (!products.TryGetValue(ProductCodeOf(at, line.ProductCode), out var product))
        {
            throw at.Refused("productCode", $"no line of {PackageFile.Products} has it.");
        }

        if (CurrencyOf(at, line.Currency) != product.Currency)
        {
            throw at.Refused("currency", $"it is not that of the product in {PackageFile.Products}.");
        }

        var account = new AccountToTakeOn
        {
            Number = number,
            Customer = customer,
            Product = product.Code,
            FirstOpenedOn = NotAfter(asAt, at, "firstOpenedOn", line.FirstOpenedOn),
            UnusedSince = NotAfter(asAt, at, "unusedSince", line.UnusedSince),
            Balance = line.Balance < 0 ? throw at.Refused("balance", "it is below zero.") : MoneyOf(at, "balance", line.Balance, product.Currency),
            Freeze = line.Freeze is { } freeze ? Freeze(at, freeze) : null,
            Holds = [.. line.Holds.Select((hold, index) => Hold(at, string.Create(CultureInfo.InvariantCulture, $"holds[{index}]"), hold, product.Currency))],
        };
        return account.Holds.Count > TakingOnAccounts.MostHolds ? throw at.Refused("holds", $"there are more than {TakingOnAccounts.MostHolds}.")
            : account.OnHold > account.Balance ? throw at.Refused("holds", "they add up to more than the balance.")
            : new AccountWithInterest(account, Interest(at, line.OpeningAccruedInterest, product.Currency));
    }

    private static UnroundedAmount Interest(Place at, decimal amount, Currency currency)
    {
        // An amount of more places than the core keeps would be rounded on its way in: it is refused instead.
        return amount is >= 0 and < Limit && UnroundedAmount.FromCalculation(amount, currency) is var interest && interest.Amount == amount
            ? interest
            : throw at.Refused("openingAccruedInterest", $"it is no amount from 0 up with at most {UnroundedAmount.DecimalPlaces} decimal places.");
    }

    private static HoldToTakeOn Hold(Place at, string member, HoldMembers hold, Currency currency) => new(
        hold.Amount > 0 ? MoneyOf(at, $"{member}.amount", hold.Amount, currency) : throw at.Refused($"{member}.amount", "it is not above zero."),
        ReasonOf(at, $"{member}.statedReason", hold.StatedReason));

    private static AccountFreezeToTakeOn Freeze(Place at, FreezeMembers freeze) => new(
        FreezeBlocksWords.TryOf(freeze.Blocks, out var blocks) ? blocks : throw at.Refused("freeze.blocks", "it is nothing that an account freeze of the core blocks."),
        ReasonOf(at, "freeze.statedReason", freeze.StatedReason));

    private static BusinessDate NotAfter(BusinessDate asAt, Place at, string member, DateOnly day) =>
        BusinessDate.FromDateOnly(day) is var date && date <= asAt ? date : throw at.Refused(member, "it is after the day as at.");

    private static StatedReason ReasonOf(Place at, string member, string text) =>
        StatedReason.TryOf(text, out var reason) ? reason : throw at.Refused(member, "it is no stated reason that the core takes.");

    private static CustomerNumber CustomerNumberOf(Place at, string text) =>
        CustomerNumber.TryOf(text, out var number) ? number : throw at.Refused("customerNumber", "it is no customer number.");

    private static ProductCode ProductCodeOf(Place at, string text) => ProductCode.TryOf(text, out var code) ? code : throw at.Refused("productCode", "it is no product code.");

    private static Currency CurrencyOf(Place at, string text) => Currency.TryFromCode(text, out var currency) ? currency : throw at.Refused("currency", "it is no currency that the bank knows.");

    private static Money MoneyOf(Place at, string member, decimal amount, Currency currency) =>
        Money.TryOf(amount, currency, out var money) ? money : throw at.Refused(member, "it is no money of its currency.");
}
