namespace MyBank.FineractStandIn;

/// <summary>
/// What the stand-in holds for an extract (MG4 R30, the table "What the stand-in learns"): the customers with
/// their identifiers, the GL accounts with their running balances, the products with their accounting, and the tax groups.
/// </summary>
public sealed partial class StandIn
{
    private readonly List<StandInCustomer> _customers = [];
    private readonly List<StandInGlAccount> _glAccounts = [];
    private readonly List<StandInTaxGroup> _taxGroups = [];
    private Dictionary<long, decimal> _runningBalances = [];

    /// <summary>The id the next customer gets, unless the test gives one.</summary>
    public long NextCustomerId { get; set; } = 1;

    /// <summary>The id the next client identifier gets.</summary>
    public long NextIdentifierId { get; set; } = 1;

    /// <summary>The id the next tax group gets.</summary>
    public long NextTaxGroupId { get; set; } = 1;

    public StandInCustomer AddPerson(string? customerNumber, string firstName, string lastName, DateOnly openedOn, long? id = null) =>
        Add(new StandInCustomer(this, id ?? NextCustomerId++, customerNumber, openedOn) { FirstName = firstName, LastName = lastName });

    public StandInCustomer AddEntity(string? customerNumber, string name, DateOnly openedOn, long? id = null) =>
        Add(new StandInCustomer(this, id ?? NextCustomerId++, customerNumber, openedOn) { FullName = name });

    private StandInCustomer Add(StandInCustomer customer)
    {
        lock (Gate)
        {
            _customers.Add(customer);
            return customer;
        }
    }

    /// <summary>Adds a GL account and gives back its id.</summary>
    public long AddGlAccount(string glCode, string name, GlAccountType type, long? id = null)
    {
        lock (Gate)
        {
            var account = new StandInGlAccount(id ?? (_glAccounts.Count == 0 ? 1 : _glAccounts.Max(held => held.Id) + 1), glCode, name, type);
            _glAccounts.Add(account);
            return account.Id;
        }
    }

    /// <summary>
    /// Adds the eight GL accounts that the legacy bank has for a currency (LG2 R3), with ids one after the other, and gives
    /// back those that a product names and the one that its tax is credited to.
    /// </summary>
    public (ProductAccounting Accounting, long TaxPayable) AddChart(string currency, long? firstId = null)
    {
        lock (Gate)
        {
            var next = firstId;
            long Of(int code, string name, GlAccountType type) => AddGlAccount($"{code}-{currency}", $"{name} ({currency})", type, next++);
            var settlement = Of(1010, "Settlement", GlAccountType.Asset);
            var asset = Of(1900, "Not used, asset", GlAccountType.Asset);
            var deposits = Of(2010, "Customer deposits", GlAccountType.Liability);
            var tax = Of(2030, "Withholding tax payable", GlAccountType.Liability);
            var liability = Of(2900, "Not used, liability", GlAccountType.Liability);
            var income = Of(4900, "Not used, income", GlAccountType.Income);
            var interest = Of(5010, "Interest expense", GlAccountType.Expense);
            var expense = Of(5900, "Not used, expense", GlAccountType.Expense);
            return (new ProductAccounting(settlement, deposits, interest, asset, liability, income, expense), tax);
        }
    }

    public StandInTaxGroup AddTaxGroup(string name, params StandInTaxComponent[] components)
    {
        lock (Gate)
        {
            var group = new StandInTaxGroup(NextTaxGroupId++, name, components);
            _taxGroups.Add(group);
            return group;
        }
    }

    /// <summary>Adds a product with its rate and its accounting, and with the tax group it withholds by, if any. Gives back its id.</summary>
    public long AddProduct(string shortName, string name, string currency, decimal rate, ProductAccounting accounting, StandInTaxGroup? taxGroup = null, long? id = null)
    {
        lock (Gate)
        {
            var product = new Product(id ?? _products.Count + 1, shortName, currency, 2, accounting.CustomerDeposits)
            {
                Name = name, Rate = rate, Accounting = accounting, TaxGroup = taxGroup,
            };
            _products.Add(product);
            return product.Id;
        }
    }

    /// <summary>
    /// The job <c>ACC_RBAL</c>: gives each journal entry the balance of its GL account after it, in the order of the entries'
    /// dates and then of their ids, on the side of the GL account's type (LG6 R43, R81).
    /// </summary>
    public void RunJob()
    {
        lock (Gate)
        {
            _runningBalances = [];
            foreach (var entries in EveryEntry().GroupBy(held => held.Entry.GlAccountId))
            {
                var debitSide = _glAccounts.Find(account => account.Id == entries.Key)?.Type is GlAccountType.Asset or GlAccountType.Expense;
                var balance = 0m;
                foreach (var (_, entry) in entries.OrderBy(held => held.Entry.TransactionDate).ThenBy(held => held.Entry.Id))
                {
                    balance += entry.Debit == debitSide ? entry.Amount : -entry.Amount;
                    _runningBalances.Add(entry.Id, balance);
                }
            }
        }
    }

    private IEnumerable<(StandInAccount Account, StandInEntry Entry)> EveryEntry() =>
        _accounts.SelectMany(account => account.BothSides.Select(entry => (account, entry)));
}
