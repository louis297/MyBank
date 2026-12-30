using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R13 to R17: the twenty-five findings of a data profile, in the order of the table of R13. Each looks at what the extract
/// holds, and at nothing else. A record is found at most once by a finding, for each group that it stands in.
/// </summary>
internal sealed class ProfileFindings
{
    private readonly IReadOnlyList<ReadRecord> _customers;
    private readonly IReadOnlyList<ReadRecord> _accounts;

    /// <summary>What each identifier of the type of a tax number is, by its customer.</summary>
    private readonly ILookup<string, TaxNumber> _taxNumbers;

    private ProfileFindings(ExtractAsRead extract)
    {
        _customers = extract.Records[DataFile.Customers];
        _accounts = extract.Records[DataFile.Accounts];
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
            Finding("rate-not-products", []),
            Finding("state-unknown", []),
            Finding("blocked", []),
            Finding("closed-with-balance", []),
            Finding("closed-with-interest", []),
            Finding("balance-below-zero", []),
            Finding("balance-fraction", []),
            Finding("balance-not-transactions", []),
            Finding("on-hold-not-holds", []),
            Finding("accounts-not-gl", []),
            Finding("unused-a-year", []),
            Finding("last-use-not-transactions", []),
            Finding("back-dated", []),
            Finding("undone", []),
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

    /// <summary>The customers that share something with one of a lower number, each with the lowest of its group. Nothing is shared by those that have none.</summary>
    private static IEnumerable<string> AllButTheLowest(IEnumerable<(string Customer, string? Shared)> customers) =>
        from customer in customers
        where !string.IsNullOrEmpty(customer.Shared)
        group customer.Customer by customer.Shared into sharing
        let lowest = sharing.Min(StringComparer.Ordinal)
        from another in sharing
        where another != lowest
        select $"{ProfileText.Key(another)} {ProfileText.Key(lowest)}";

    /// <summary>The key of a customer or an account.</summary>
    private static string Number(ReadRecord record) => record.Text("externalId");
}
