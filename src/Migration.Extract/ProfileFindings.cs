using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R13 to R17: the twenty-five findings of a data profile, in the order of the table of R13. Each looks at what the extract
/// holds, and at nothing else. A record is found at most once by a finding, for each group that it stands in.
/// </summary>
internal sealed class ProfileFindings
{
    /// <summary>R17: the dormancy period that the products of a local bank set (PE5 R23). The profile reads no product of the new core.</summary>
    private const int DormancyPeriod = 365;

    /// <summary>What stands for a date that is not there.</summary>
    private const string NoDate = "none";

    /// <summary>The business date of a load: the day after the extract is as at.</summary>
    private readonly DateOnly _openDate;
    private readonly IReadOnlyList<ReadRecord> _customers;
    private readonly IReadOnlyList<ReadRecord> _accounts;
    private readonly IReadOnlyDictionary<string, ReadRecord> _products;
    private readonly IReadOnlyList<ReadRecord> _glAccounts;
    private readonly ILookup<string, ReadRecord> _transactions;

    /// <summary>What each identifier of the type of a tax number is, by its customer.</summary>
    private readonly ILookup<string, TaxNumber> _taxNumbers;

    private ProfileFindings(ExtractAsRead extract)
    {
        _openDate = extract.AsAt.AddDays(1);
        _customers = extract.Records[DataFile.Customers];
        _accounts = extract.Records[DataFile.Accounts];
        _products = extract.Records[DataFile.Products].ToDictionary(product => product.Text("shortName"));
        _glAccounts = extract.Records[DataFile.GlAccounts];
        _transactions = extract.Records[DataFile.Transactions].ToLookup(transaction => transaction.Text("account"));
        _taxNumbers = extract.Records[DataFile.Identifiers]
            .Where(identifier => identifier.Text("documentType") == TaxNumber.IdentifierType)
            .ToLookup(identifier => identifier.Text("client"), identifier => TaxNumber.Of(identifier.Text("documentKey")));
    }

    public static IReadOnlyList<ProfileFinding> Of(ExtractAsRead extract)
    {
        var findings = new ProfileFindings(extract);
        return
        [
            Finding("customer-number-unread", findings.Customers(number => CustomerNumber.Read(number) is null)),
            Finding("customer-number-issued", findings.Customers(number => CustomerNumber.Read(number) is { IsFree: false })),
            Finding("same-tax-number", findings.CustomersWithOneTaxNumber()),
            Finding("same-name", findings.CustomersWithOneName()),
            Finding("no-tax-number", findings.Customers(number => !findings._taxNumbers[number].Any())),
            Finding("tax-number-spelled", findings.CustomersWhoseTaxNumberIs(TaxNumberSpelling.Spelled)),
            Finding("tax-number-fails", findings.CustomersWhoseTaxNumberIs(TaxNumberSpelling.Fails)),
            Finding("tax-number-text", findings.CustomersWhoseTaxNumberIs(TaxNumberSpelling.Text)),
            Finding("no-account-in-use", findings.CustomersWithNoActiveAccount()),
            Finding("account-number-unread", findings.Accounts(number => AccountNumber.Read(number) is null)),
            Finding("account-number-issued", findings.Accounts(number => AccountNumber.Read(number) is { IsFree: false })),
            Finding("rate-not-products", findings.AccountsWithAnotherRate()),
            Finding("state-unknown", findings.AccountsInAnotherState()),
            Finding("blocked", findings.BlockedAccounts()),
            Finding("closed-with-balance", findings.ClosedAccountsThatShow("accountBalance")),
            Finding("closed-with-interest", findings.ClosedAccountsThatShow("interestNotPosted")),
            Finding("balance-below-zero", findings.AccountsWhoseBalance((_, balance) => balance < 0)),
            Finding("balance-fraction", findings.AccountsWhoseBalance((product, balance) => ReadAmount.Places(balance) > product.Whole("decimalPlaces"))),
            Finding("balance-not-transactions", findings.AccountsThatDiffer("accountBalance", AccountMoney.Given)),
            Finding("on-hold-not-holds", findings.AccountsThatDiffer("savingsAmountOnHold", AccountMoney.OnHold)),
            Finding("accounts-not-gl", findings.GlAccountsThatDiffer()),
            Finding("unused-a-year", findings.AccountsUnusedForAYear()),
            Finding("last-use-not-transactions", findings.AccountsWithAnotherLastUse()),
            Finding("back-dated", findings.AccountsWithBusinessThatIs(transaction => transaction.DateOrNull("submittedOnDate") > transaction.DateOrNull("date"))),
            Finding("undone", findings.AccountsWithBusinessThatIs(transaction => transaction.FlagOrNull("reversed") == true)),
        ];
    }

    private static ProfileFinding Finding(string word, IEnumerable<string> found) => new(word, [.. found.Distinct()]);

    private IEnumerable<string> Customers(Func<string, bool> isFound) => _customers.Select(Number).Where(isFound).Select(ProfileText.Key);

    private IEnumerable<string> Accounts(Func<string, bool> isFound) => _accounts.Select(Number).Where(isFound).Select(ProfileText.Key);

    private IEnumerable<string> CustomersWhoseTaxNumberIs(TaxNumberSpelling spelling) =>
        Customers(number => _taxNumbers[number].Any(taxNumber => taxNumber.Spelling == spelling));

    /// <summary>R14: strong evidence that two customers are one person.</summary>
    private IEnumerable<string> CustomersWithOneTaxNumber() =>
        AllButTheLowest(_customers.Select(Number).SelectMany(customer => _taxNumbers[customer].Select(taxNumber => (customer, taxNumber.Number))));

    /// <summary>R14: weak evidence. The name is compared in capital letters, by the rule of no language.</summary>
    private IEnumerable<string> CustomersWithOneName() =>
        AllButTheLowest(_customers.Select(customer => (Number(customer), customer.TextOrNull("displayName")?.ToUpperInvariant())));

    private IEnumerable<string> CustomersWithNoActiveAccount()
    {
        var inUse = _accounts.Where(account => account.Text("status") == LegacyCodes.Active).Select(account => account.Text("client")).ToHashSet(StringComparer.Ordinal);
        return Customers(number => !inUse.Contains(number));
    }

    /// <summary>R15: a rate is the account's own (LG6 R74), and is compared as a decimal.</summary>
    private IEnumerable<string> AccountsWithAnotherRate() =>
        from account in _accounts
        let rates = (Own: Figure(account, "nominalAnnualInterestRate"), Products: Figure(_products[account.Text("product")], "nominalAnnualInterestRate"))
        where rates.Own != rates.Products
        select Line(account, ReadAmount.Plain(rates.Own), ReadAmount.Plain(rates.Products));

    private IEnumerable<string> AccountsInAnotherState() =>
        from account in _accounts
        let status = account.Text("status")
        where status is not (LegacyCodes.Active or LegacyCodes.Closed)
        select Line(account, Without(LegacyCodes.AccountStatusStart, status));

    private IEnumerable<string> BlockedAccounts() =>
        from account in _accounts
        let subStatus = account.Text("subStatus")
        where subStatus != LegacyCodes.NotBlocked
        select Line(account, Without(LegacyCodes.AccountSubStatusStart, subStatus));

    private IEnumerable<string> ClosedAccountsThatShow(string figure) =>
        from account in _accounts
        where account.Text("status") == LegacyCodes.Closed && Figure(account, figure) != 0
        select Line(account, ReadAmount.Plain(Figure(account, figure)));

    private IEnumerable<string> AccountsWhoseBalance(Func<ReadRecord, decimal, bool> isFound) =>
        from account in _accounts
        let balance = Figure(account, "accountBalance")
        where isFound(_products[account.Text("product")], balance)
        select Line(account, ReadAmount.Plain(balance));

    /// <summary>R16: the accounts with a figure that is not what their transactions say, with both.</summary>
    private IEnumerable<string> AccountsThatDiffer(string figure, Func<IEnumerable<ReadRecord>, decimal> said) =>
        from account in _accounts
        let figures = (Shown: Figure(account, figure), Said: said(_transactions[Number(account)]))
        where figures.Shown != figures.Said
        select Line(account, ReadAmount.Plain(figures.Shown), ReadAmount.Plain(figures.Said));

    /// <summary>R16: the GL accounts that a product names as its control account, and that the accounts of those products do not add up to.</summary>
    private IEnumerable<string> GlAccountsThatDiffer()
    {
        var under = _products.Values
            .SelectMany(product => product.Pairs("accountingMappings").Where(pair => pair.Name == "savingsControlAccount").Select(pair => (Code: pair.Value, Product: product.Text("shortName"))))
            .ToLookup(pair => pair.Code, pair => pair.Product);
        return from glAccount in _glAccounts
               let code = glAccount.Text("glCode")
               where under.Contains(code)
               let sum = _accounts.Where(account => under[code].Contains(account.Text("product"))).Sum(account => Figure(account, "accountBalance"))
               let balance = Figure(glAccount, "runningBalance")
               where sum != balance
               select $"{ProfileText.Key(code)} {ReadAmount.Plain(sum)} {ReadAmount.Plain(balance)}";
    }

    /// <summary>R17: the active accounts that a first close would make dormant under that period.</summary>
    private IEnumerable<string> AccountsUnusedForAYear() =>
        from account in _accounts
        let lastUse = account.DateOrNull("lastActiveTransactionDate")
        where account.Text("status") == LegacyCodes.Active && lastUse <= _openDate.AddDays(-DormancyPeriod)
        select Line(account, Written(lastUse));

    /// <summary>R17: the last use of an account is its latest deposit or withdrawal that stands, or its activation (LG6 R76).</summary>
    private IEnumerable<string> AccountsWithAnotherLastUse() =>
        from account in _accounts
        let shown = account.DateOrNull("lastActiveTransactionDate")
        let given = Business(account).Where(transaction => transaction.FlagOrNull("reversed") == false).Max(transaction => transaction.DateOrNull("date")) ?? account.DateOrNull("activatedOnDate")
        where shown != given
        select Line(account, Written(shown), Written(given));

    private IEnumerable<string> AccountsWithBusinessThatIs(Func<ReadRecord, bool> isFound) =>
        from account in _accounts
        let number = Business(account).Count(isFound)
        where number > 0
        select Line(account, ProfileText.Number(number));

    /// <summary>The deposits and the withdrawals of an account. An interest posting that Fineract made anew is no business (LG6 R35).</summary>
    private IEnumerable<ReadRecord> Business(ReadRecord account) =>
        _transactions[Number(account)].Where(transaction => transaction.Text("transactionType") is LegacyCodes.Deposit or LegacyCodes.Withdrawal);

    private static string Written(DateOnly? date) => date is { } day ? Member.Written(day) : NoDate;

    /// <summary>The customers that share something with one of a lower number, each with the lowest of its group. Nothing is shared by those that have none.</summary>
    private static IEnumerable<string> AllButTheLowest(IEnumerable<(string Customer, string? Shared)> customers) =>
        from customer in customers
        where !string.IsNullOrEmpty(customer.Shared)
        group customer.Customer by customer.Shared into sharing
        let lowest = sharing.Min(StringComparer.Ordinal)
        from another in sharing
        where another != lowest
        select $"{ProfileText.Key(another)} {ProfileText.Key(lowest)}";

    /// <summary>A figure that Fineract does not give counts as zero.</summary>
    private static decimal Figure(ReadRecord record, string member) => record.AmountOrNull(member)?.Value ?? 0;

    /// <summary>An account, with what the table of R13 names beside its key.</summary>
    private static string Line(ReadRecord account, params string[] beside) => $"{ProfileText.Key(Number(account))} {ProfileText.Last(string.Join(' ', beside))}";

    private static string Without(string start, string code) => code.StartsWith(start, StringComparison.Ordinal) ? code[start.Length..] : code;

    /// <summary>The key of a customer or an account.</summary>
    private static string Number(ReadRecord record) => record.Text("externalId");
}
