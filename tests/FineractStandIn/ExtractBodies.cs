using System.Globalization;
using System.Text.Json;

namespace MyBank.FineractStandIn;

/// <summary>
/// The bodies of the reads of an extract, in Fineract's shapes (MG4, "Routes and wire shapes"), as far as the extract reads
/// them and a little more. A member that Fineract leaves out is left out here.
/// </summary>
internal static partial class Bodies
{
    /// <summary>A page of a list or of a search: the total under one name, and the entries under another.</summary>
    public static string Page<T>(string total, string entries, int count, IEnumerable<T> page, Action<Utf8JsonWriter, T> write) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber(total, count);
        json.WriteStartArray(entries);
        foreach (var entry in page)
        {
            write(json, entry);
        }

        json.WriteEndArray();
        json.WriteEndObject();
    });

    private static string Array<T>(IEnumerable<T> entries, Action<Utf8JsonWriter, T> write) => Text(json =>
    {
        json.WriteStartArray();
        foreach (var entry in entries)
        {
            write(json, entry);
        }

        json.WriteEndArray();
    });

    public static void Customer(Utf8JsonWriter json, StandInCustomer customer)
    {
        var (person, closed) = (customer.FullName is null, customer.ClosedOn is not null);
        json.WriteStartObject();
        json.WriteNumber("id", customer.Id);
        json.WriteString("accountNo", customer.Id.ToString("D9", CultureInfo.InvariantCulture));
        TextIfAny(json, "externalId", customer.CustomerNumber);
        Coded(json, "status", closed ? 600 : 300, closed ? "clientStatusType.closed" : "clientStatusType.active", closed ? "Closed" : "Active");
        json.WriteBoolean("active", !closed);
        Date(json, "activationDate", customer.ActivatedOn);
        TextIfAny(json, "firstname", customer.FirstName);
        TextIfAny(json, "lastname", customer.LastName);
        TextIfAny(json, "fullname", customer.FullName);
        json.WriteString("displayName", customer.FullName ?? $"{customer.FirstName} {customer.LastName}");
        json.WriteStartObject("gender");
        json.WriteEndObject();
        json.WriteStartObject("timeline");
        Date(json, "submittedOnDate", customer.SubmittedOn);
        json.WriteString("submittedByUsername", "mifos");
        Date(json, "activatedOnDate", customer.ActivatedOn);
        DateIfAny(json, "closedOnDate", customer.ClosedOn);
        json.WriteEndObject();
        Coded(json, "legalForm", person ? 1 : 2, person ? "legalFormType.person" : "legalFormType.entity", person ? "Person" : "Entity");
        json.WriteEndObject();
    }

    public static string Identifiers(StandInCustomer customer) => Array(customer.Identifiers, (json, identifier) =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", identifier.Id);
        json.WriteNumber("clientId", customer.Id);
        json.WriteStartObject("documentType");
        json.WriteNumber("id", 23);
        json.WriteString("name", identifier.Type);
        json.WriteEndObject();
        json.WriteString("documentKey", identifier.Key);
        json.WriteString("status", "clientIdentifierStatusType.active");
        json.WriteEndObject();
    });

    /// <summary>An account as the list gives it, with a summary worked out from the transactions that it holds.</summary>
    public static void ListedAccount(Utf8JsonWriter json, StandInAccount account)
    {
        json.WriteStartObject();
        json.WriteNumber("id", account.Id);
        json.WriteString("accountNo", account.Id.ToString("D9", CultureInfo.InvariantCulture));
        TextIfAny(json, "externalId", account.HasNoExternalId ? null : account.AccountNumber);
        json.WriteNumber("clientId", account.ClientId);
        json.WriteNumber("savingsProductId", account.ProductId);
        var (id, state) = account.Closed ? (600, "closed") : account.ActivatedOn is null ? (100, "submitted.and.pending.approval") : (300, "active");
        Coded(json, "status", id, "savingsAccountStatusType." + state, state, ("active", id == 300), ("closed", account.Closed));
        var (sub, block) = account.Blocked switch
        {
            AccountBlock.Both => (400, "block"),
            AccountBlock.Credits => (500, "blockCredit"),
            AccountBlock.Debits => (600, "blockDebit"),
            _ => (0, "none"),
        };
        Coded(json, "subStatus", sub, "SavingsAccountSubStatusEnum." + block, block);
        json.WriteStartObject("timeline");
        DateIfAny(json, "submittedOnDate", account.SubmittedOn);
        json.WriteString("submittedByUsername", "mifos");
        DateIfAny(json, "approvedOnDate", account.ApprovedOn);
        DateIfAny(json, "activatedOnDate", account.ActivatedOn);
        DateIfAny(json, "closedOnDate", account.ClosedOn);
        json.WriteEndObject();
        Currency(json, account.Currency, account.DecimalPlaces);
        Amount(json, "nominalAnnualInterestRate", account.Rate);
        json.WriteBoolean("allowOverdraft", false);
        json.WriteBoolean("withHoldTax", account.Product.TaxGroup is not null);
        TaxGroupOf(json, account.Product.TaxGroup);

        var counted = account.Transactions.Where(transaction => transaction is { Reversed: false, HeldBack: false }).ToList();
        decimal? Sum(TransactionKind kind) => counted.Any(transaction => transaction.Kind == kind) ? counted.Where(transaction => transaction.Kind == kind).Sum(transaction => transaction.Amount) : null;
        var moved = counted.Where(transaction => transaction.Kind == TransactionKind.Deposit || transaction.Kind == TransactionKind.Withdrawal).Select(transaction => (DateOnly?)transaction.Date).Max();
        DateIfAny(json, "lastActiveTransactionDate", moved ?? account.ActivatedOn);
        var held = account.Transactions.Where(transaction => transaction.Kind == TransactionKind.OnHold).ToList();
        AmountIfAny(json, "savingsAmountOnHold", held.Count == 0 ? null : held.Where(transaction => transaction.ReleaseId == 0).Sum(transaction => transaction.Amount));

        json.WriteStartObject("summary");
        AmountIfAny(json, "totalDeposits", Sum(TransactionKind.Deposit));
        AmountIfAny(json, "totalWithdrawals", Sum(TransactionKind.Withdrawal));
        var posted = Sum(TransactionKind.InterestPosting);
        if (account.InterestAsAt is not null)
        {
            Amount(json, "totalInterestEarned", (posted ?? 0m) + decimal.Parse(account.InterestNotPosted, CultureInfo.InvariantCulture));
        }

        Digits(json, "totalInterestPosted", posted is null ? "0" : Six(posted.Value));
        AmountIfAny(json, "totalWithholdTax", Sum(TransactionKind.WithholdTax));
        Amount(json, "accountBalance", account.Balance);
        Digits(json, "interestNotPosted", account.InterestNotPosted);
        DateIfAny(json, "lastInterestCalculationDate", account.InterestAsAt);
        DateIfAny(json, "interestPostedTillDate", counted.Where(transaction => transaction.Kind == TransactionKind.InterestPosting).Select(transaction => (DateOnly?)transaction.Date).Max());
        Amount(json, "availableBalance", account.AvailableBalance);
        json.WriteEndObject();
        json.WriteEndObject();
    }

    /// <summary>A transaction as the search gives it. A hold that was released names its release, and any other has <c>0</c> there.</summary>
    public static void SearchedTransaction(Utf8JsonWriter json, StandInAccount account, StandInTransaction transaction, decimal balance)
    {
        json.WriteStartObject();
        json.WriteNumber("id", transaction.Id);
        Coded(json, "transactionType", transaction.Kind.Id, transaction.Kind.Code, transaction.Kind.Value);
        json.WriteString("entryType", transaction.IsCredit ? "CREDIT" : "DEBIT");
        json.WriteNumber("accountId", account.Id);
        json.WriteString("accountNo", account.Id.ToString("D9", CultureInfo.InvariantCulture));
        TextIfAny(json, "externalId", transaction.ExternalId);
        Date(json, "date", transaction.Date);
        Currency(json, account.Currency, account.DecimalPlaces);
        Amount(json, "amount", transaction.Amount);
        Amount(json, "runningBalance", balance);
        json.WriteBoolean("reversed", transaction.Reversed);
        Date(json, "submittedOnDate", transaction.SubmittedOn);
        json.WriteString("submittedByUsername", "mifos");
        json.WriteNumber("releaseTransactionId", transaction.ReleaseId);
        json.WriteEndObject();
    }

    public static string GlAccounts(IReadOnlyList<StandInGlAccount> accounts) => Array(accounts.OrderBy(account => account.GlCode, StringComparer.Ordinal), (json, account) =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", account.Id);
        json.WriteString("name", account.Name);
        json.WriteString("glCode", account.GlCode);
        json.WriteBoolean("disabled", false);
        json.WriteBoolean("manualEntriesAllowed", false);
        GlTypeOf(json, "type", account.Type);
        Coded(json, "usage", 1, "accountUsage.detail", "DETAIL");
        json.WriteEndObject();
    });

    public static string TaxGroups(IReadOnlyList<StandInTaxGroup> groups, IReadOnlyList<StandInGlAccount> glAccounts) => Array(groups, (json, group) =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", group.Id);
        json.WriteString("name", group.Name);
        json.WriteStartArray("taxAssociations");
        foreach (var component in group.Components)
        {
            json.WriteStartObject();
            json.WriteNumber("id", group.Id);
            json.WriteStartObject("taxComponent");
            json.WriteNumber("id", group.Id);
            json.WriteString("name", component.Name);
            Amount(json, "percentage", component.Percentage);
            GlAccountOf(json, "creditAccount", glAccounts.Single(account => account.Id == component.CreditAccount));
            json.WriteString("startDate", component.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            json.WriteEndObject();
            // The date of an association is a text, where every other date is an array.
            json.WriteString("startDate", component.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    });

    /// <summary>
    /// The list of products, with no <c>accountingMappings</c>. Fineract gives it in no order that a reader can count on: two
    /// banks with the same four products gave them in two orders. Here it is the order in which a test added them.
    /// </summary>
    public static string Products(IReadOnlyList<Product> products) => Array(products, (json, product) =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", product.Id);
        json.WriteString("name", product.Name);
        json.WriteString("shortName", product.ShortName);
        Currency(json, product.Currency, product.DecimalPlaces);
        Amount(json, "nominalAnnualInterestRate", product.Rate);
        Coded(json, "interestCompoundingPeriodType", 4, "savings.interest.period.savingsCompoundingInterestPeriodType.monthly", "Monthly");
        Coded(json, "interestPostingPeriodType", 4, "savings.interest.posting.period.savingsPostingInterestPeriodType.monthly", "Monthly");
        Coded(json, "interestCalculationType", 1, "savingsInterestCalculationType.dailybalance", "Daily Balance");
        Coded(json, "interestCalculationDaysInYearType", 365, "savingsInterestCalculationDaysInYearType.days365", "365 Days");
        json.WriteBoolean("allowOverdraft", false);
        json.WriteBoolean("withHoldTax", product.TaxGroup is not null);
        TaxGroupOf(json, product.TaxGroup);
        Coded(json, "accountingRule", 2, "accountingRuleType.cash", "CASH BASED");
        json.WriteBoolean("isDormancyTrackingActive", false);
        json.WriteEndObject();
    });

    /// <summary>
    /// A journal entry of any GL account. <paramref name="running"/> is given when the running balance was asked for: whether
    /// the job has run since the entry was made, and the balance that it gave.
    /// </summary>
    public static void JournalEntry(
        Utf8JsonWriter json, StandInAccount account, StandInEntry entry, StandInGlAccount? glAccount, (bool Computed, decimal Balance)? running)
    {
        json.WriteStartObject();
        json.WriteNumber("id", entry.Id);
        if (glAccount is not null)
        {
            json.WriteString("glAccountName", glAccount.Name);
            json.WriteNumber("glAccountId", glAccount.Id);
            json.WriteString("glAccountCode", glAccount.GlCode);
            GlTypeOf(json, "glAccountType", glAccount.Type);
        }

        Date(json, "transactionDate", entry.TransactionDate);
        Coded(json, "entryType", entry.Debit ? 2 : 1, entry.Debit ? "journalEntrytType.debit" : "journalEntryType.credit", entry.Debit ? "DEBIT" : "CREDIT");
        Amount(json, "amount", entry.Amount);
        Currency(json, account.Currency, account.DecimalPlaces);
        json.WriteString("transactionId", "S" + entry.TransactionId.ToString(CultureInfo.InvariantCulture));
        json.WriteBoolean("reversed", false);
        if (running is { } asked)
        {
            Amount(json, "organizationRunningBalance", asked.Balance);
            json.WriteBoolean("runningBalanceComputed", asked.Computed);
        }

        Date(json, "submittedOnDate", entry.SubmittedOn);
        json.WriteEndObject();
    }

    private static void GlTypeOf(Utf8JsonWriter json, string name, GlAccountType type) =>
        Coded(json, name, (int)type, "accountType." + type.ToString().ToLowerInvariant(), type.ToString().ToUpperInvariant());

    private static void GlAccountOf(Utf8JsonWriter json, string name, StandInGlAccount account)
    {
        json.WriteStartObject(name);
        json.WriteNumber("id", account.Id);
        json.WriteString("name", account.Name);
        json.WriteString("glCode", account.GlCode);
        json.WriteEndObject();
    }

    private static void TaxGroupOf(Utf8JsonWriter json, StandInTaxGroup? group)
    {
        if (group is not null)
        {
            json.WriteStartObject("taxGroup");
            json.WriteNumber("id", group.Id);
            json.WriteString("name", group.Name);
            json.WriteEndObject();
        }
    }

    private static void TextIfAny(Utf8JsonWriter json, string name, string? value)
    {
        if (value is not null)
        {
            json.WriteString(name, value);
        }
    }

    private static void DateIfAny(Utf8JsonWriter json, string name, DateOnly? date)
    {
        if (date is { } day)
        {
            Date(json, name, day);
        }
    }

    private static void AmountIfAny(Utf8JsonWriter json, string name, decimal? amount)
    {
        if (amount is { } value)
        {
            Amount(json, name, value);
        }
    }

    private static string Six(decimal amount) => amount.ToString("F6", CultureInfo.InvariantCulture);

    private static void Digits(Utf8JsonWriter json, string name, string digits)
    {
        json.WritePropertyName(name);
        json.WriteRawValue(digits);
    }
}
