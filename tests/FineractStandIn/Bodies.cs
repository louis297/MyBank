using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace MyBank.FineractStandIn;

/// <summary>
/// The bodies the stand-in answers with, in Fineract's shapes (CH9, "Routes and wire shapes"), as far as the adapter
/// reads them and a little more. An amount is a number with six decimal places (LG6 R13), a date an array of three.
/// </summary>
internal static partial class Bodies
{
    public static string BusinessDates(DateOnly? date) => Text(json =>
    {
        json.WriteStartArray();
        if (date is { } today)
        {
            Entry("Business Date", "BUSINESS_DATE", today);
            Entry("Close of Business Date", "COB_DATE", today.AddDays(-1));
        }

        json.WriteEndArray();

        void Entry(string description, string type, DateOnly value)
        {
            json.WriteStartObject();
            json.WriteString("description", description);
            json.WriteString("type", type);
            Date(json, "date", value);
            json.WriteEndObject();
        }
    });

    public static string Account(StandInAccount account) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", account.Id);
        json.WriteString("accountNo", account.Id.ToString("D9", CultureInfo.InvariantCulture));
        json.WriteString("externalId", account.AccountNumber);
        json.WriteNumber("savingsProductId", account.ProductId);
        Coded(
            json, "status", account.Closed ? 600 : 300, "savingsAccountStatusType." + (account.Closed ? "closed" : "active"), account.Closed ? "Closed" : "Active",
            ("active", !account.Closed), ("closed", account.Closed));
        json.WriteStartObject("subStatus");
        json.WriteBoolean("none", account.Blocked == AccountBlock.None);
        json.WriteBoolean("block", account.Blocked == AccountBlock.Both);
        json.WriteBoolean("blockCredit", account.Blocked == AccountBlock.Credits);
        json.WriteBoolean("blockDebit", account.Blocked == AccountBlock.Debits);
        json.WriteEndObject();
        Currency(json, account.Currency, account.DecimalPlaces);
        json.WriteStartObject("summary");
        Amount(json, "accountBalance", account.Balance);
        Amount(json, "availableBalance", account.AvailableBalance);
        json.WriteEndObject();
        json.WriteEndObject();
    });

    public static string Product(Product product, IReadOnlyList<StandInGlAccount> glAccounts) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", product.Id);
        json.WriteString("shortName", product.ShortName);
        Currency(json, product.Currency, product.DecimalPlaces);
        if (product.Accounting is { } accounting)
        {
            json.WriteStartObject("accountingMappings");
            foreach (var (name, id) in accounting.Mappings)
            {
                GlAccountOf(json, name, glAccounts.Single(account => account.Id == id));
            }

            json.WriteEndObject();
        }
        else if (product.ControlAccountId is { } control)
        {
            json.WriteStartObject("accountingMappings");
            json.WriteStartObject("savingsControlAccount");
            json.WriteNumber("id", control);
            json.WriteString("name", $"Customer deposits ({product.Currency})");
            json.WriteString("glCode", "2010-" + product.Currency);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        json.WriteEndObject();
    });

    public static string Journal(StandInAccount? account, long glAccountId, int total, IReadOnlyList<StandInEntry> page, bool details) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber("totalFilteredRecords", total);
        json.WriteStartArray("pageItems");
        foreach (var entry in page)
        {
            json.WriteStartObject();
            json.WriteNumber("id", entry.Id);
            json.WriteNumber("glAccountId", glAccountId);
            json.WriteString("glAccountCode", "2010-" + account!.Currency);
            Date(json, "transactionDate", entry.TransactionDate);
            // The code of a debit is in Fineract's spelling.
            Coded(json, "entryType", entry.Debit ? 2 : 1, entry.Debit ? "journalEntrytType.debit" : "journalEntryType.credit", entry.Debit ? "DEBIT" : "CREDIT");
            Amount(json, "amount", entry.Amount);
            Currency(json, account.Currency, account.DecimalPlaces);
            json.WriteString("transactionId", "S" + entry.TransactionId.ToString(CultureInfo.InvariantCulture));
            json.WriteBoolean("manualEntry", false);
            Coded(json, "entityType", 2, "productType.saving", "SAVING");
            json.WriteNumber("entityId", account.Id);
            json.WriteBoolean("reversed", false);
            if (details)
            {
                json.WriteStartObject("transactionDetails");
                json.WriteNumber("transactionId", entry.TransactionId);
                Coded(json, "transactionType", entry.Kind.Id, entry.Kind.Code, entry.Kind.Value);
                json.WriteEndObject();
            }

            Date(json, "submittedOnDate", entry.SubmittedOn);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    });

    public static string PaymentTypes(long? moneyTransfer) => Text(json =>
    {
        json.WriteStartArray();
        if (moneyTransfer is { } id)
        {
            Type(id, "Money Transfer");
        }

        Type(moneyTransfer == 2 ? 1 : 2, "Repayment Adjustment Chargeback");
        json.WriteEndArray();

        void Type(long type, string name)
        {
            json.WriteStartObject();
            json.WriteNumber("id", type);
            json.WriteString("name", name);
            json.WriteEndObject();
        }
    });

    /// <summary>A transaction read by itself. One with no external id has no such member (LG6 R69).</summary>
    public static string Transaction(StandInAccount account, StandInTransaction transaction) => Text(json =>
    {
        var credit = transaction.Kind == TransactionKind.Deposit || transaction.Kind == TransactionKind.InterestPosting || transaction.Kind == TransactionKind.Release;
        json.WriteStartObject();
        json.WriteNumber("id", transaction.Id);
        Coded(json, "transactionType", transaction.Kind.Id, transaction.Kind.Code, transaction.Kind.Value);
        json.WriteString("entryType", credit ? "CREDIT" : "DEBIT");
        json.WriteNumber("accountId", account.Id);
        if (transaction.ExternalId is { } externalId)
        {
            json.WriteString("externalId", externalId);
        }

        Date(json, "date", transaction.Date);
        Currency(json, account.Currency, account.DecimalPlaces);
        Amount(json, "amount", transaction.Amount);
        json.WriteBoolean("reversed", transaction.Reversed);
        Date(json, "submittedOnDate", transaction.SubmittedOn);
        json.WriteEndObject();
    });

    /// <summary>The answer to a booking. The stand-in has no customers: every account is of the customer 1.</summary>
    public static string Booked(StandInAccount account, long transaction, long paymentType) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber("officeId", 1);
        json.WriteNumber("clientId", 1);
        json.WriteNumber("savingsId", account.Id);
        json.WriteNumber("resourceId", transaction);
        json.WriteStartObject("changes");
        json.WriteNumber("paymentTypeId", paymentType);
        json.WriteEndObject();
        json.WriteEndObject();
    });

    /// <summary>Fineract's own error body, for a thing it does not have.</summary>
    public static string NotFound(string entryCode) => Refusal(404, "error.msg.resource.not.found", "The requested resource is not available.", entryCode);

    /// <summary>What Fineract's validation refuses (LG6 R9).</summary>
    public static (int Status, string Body) Invalid(string entryCode) =>
        (400, Refusal(400, "validation.msg.validation.errors.exist", "Validation errors exist.", entryCode));

    /// <summary>A withdrawal the available balance does not cover (LG6 R9, R40).</summary>
    public static (int Status, string Body) LackOfMoney() => RuleViolation("error.msg.savingsaccount.transaction.insufficient.account.balance");

    /// <summary>A write that a block of the account keeps off it (LG6 R72).</summary>
    public static (int Status, string Body) Blocked(AccountBlock block) => RuleViolation(block switch
    {
        AccountBlock.Debits => "error.msg.savings.account.debit.transaction.not.allowed",
        AccountBlock.Credits => "error.msg.savings.account.credit.transaction.not.allowed",
        _ => "error.msg.saving.account.blocked.transaction.not.allowed",
    });

    private static (int Status, string Body) RuleViolation(string entryCode) =>
        (403, Refusal(403, "validation.msg.domain.rule.violation", "Errors contain reason for domain rule violation.", entryCode));

    /// <summary>An external id that a transaction has (LG6 R24). Its text repeats the message of the database.</summary>
    public static (int Status, string Body) ExternalIdInUse(string externalId) =>
        (403, Refusal(
            403, "error.msg.data.integrity.issue",
            $"ERROR: duplicate key value violates unique constraint \"uk_m_sat_external_id\" Detail: Key (external_id)=({externalId}) already exists.",
            "error.msg.data.integrity.issue"));

    /// <summary>Another request is writing to the same account (LG6 R10). It has no entry.</summary>
    public static string Conflict() => Refusal(
        409, "error.msg.platform.service.query.conflict",
        "The server is currently unable to handle the request due to concurrent modification, please try again", entryCode: null);

    private static string Refusal(int status, string code, string message, string? entryCode) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteString("developerMessage", message);
        json.WriteString("httpStatusCode", status.ToString(CultureInfo.InvariantCulture));
        json.WriteString("defaultUserMessage", message);
        json.WriteString("userMessageGlobalisationCode", code);
        if (entryCode is not null)
        {
            json.WriteStartArray("errors");
            json.WriteStartObject();
            json.WriteString("developerMessage", message);
            json.WriteString("defaultUserMessage", message);
            json.WriteString("userMessageGlobalisationCode", entryCode);
            json.WriteString("parameterName", "id");
            json.WriteEndObject();
            json.WriteEndArray();
        }

        json.WriteEndObject();
    });

    public static string Framework(int status, string path) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteString("timestamp", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        json.WriteNumber("status", status);
        json.WriteString("error", ReasonPhrases.GetReasonPhrase(status));
        json.WriteString("path", path);
        json.WriteEndObject();
    });

    private static void Amount(Utf8JsonWriter json, string name, decimal amount)
    {
        json.WritePropertyName(name);
        json.WriteRawValue(amount.ToString("F6", CultureInfo.InvariantCulture));
    }

    private static void Date(Utf8JsonWriter json, string name, DateOnly date)
    {
        json.WriteStartArray(name);
        json.WriteNumberValue(date.Year);
        json.WriteNumberValue(date.Month);
        json.WriteNumberValue(date.Day);
        json.WriteEndArray();
    }

    private static void Currency(Utf8JsonWriter json, string code, int decimalPlaces)
    {
        json.WriteStartObject("currency");
        json.WriteString("code", code);
        json.WriteNumber("decimalPlaces", decimalPlaces);
        json.WriteEndObject();
    }

    private static void Coded(Utf8JsonWriter json, string name, int id, string code, string value, params (string Name, bool Value)[] flags)
    {
        json.WriteStartObject(name);
        json.WriteNumber("id", id);
        json.WriteString("code", code);
        json.WriteString("value", value);
        foreach (var flag in flags)
        {
            json.WriteBoolean(flag.Name, flag.Value);
        }

        json.WriteEndObject();
    }

    private static string Text(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            write(json);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
