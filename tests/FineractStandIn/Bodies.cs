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
internal static class Bodies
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
        Coded(json, "status", account.Closed ? 600 : 300, "savingsAccountStatusType." + (account.Closed ? "closed" : "active"), account.Closed ? "Closed" : "Active");
        Currency(json, account.Currency, account.DecimalPlaces);
        json.WriteStartObject("summary");
        Amount(json, "accountBalance", account.Balance);
        Amount(json, "availableBalance", account.AvailableBalance);
        json.WriteEndObject();
        json.WriteEndObject();
    });

    public static string Product(Product product) => Text(json =>
    {
        json.WriteStartObject();
        json.WriteNumber("id", product.Id);
        json.WriteString("shortName", product.ShortName);
        Currency(json, product.Currency, product.DecimalPlaces);
        if (product.ControlAccountId is { } control)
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

    /// <summary>Fineract's own error body, for a thing it does not have.</summary>
    public static string NotFound(string entryCode) => Text(json =>
    {
        const string Message = "The requested resource is not available.";
        json.WriteStartObject();
        json.WriteString("developerMessage", Message);
        json.WriteString("httpStatusCode", "404");
        json.WriteString("defaultUserMessage", Message);
        json.WriteString("userMessageGlobalisationCode", "error.msg.resource.not.found");
        json.WriteStartArray("errors");
        json.WriteStartObject();
        json.WriteString("developerMessage", Message);
        json.WriteString("defaultUserMessage", Message);
        json.WriteString("userMessageGlobalisationCode", entryCode);
        json.WriteString("parameterName", "id");
        json.WriteEndObject();
        json.WriteEndArray();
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

    private static void Coded(Utf8JsonWriter json, string name, int id, string code, string value)
    {
        json.WriteStartObject(name);
        json.WriteNumber("id", id);
        json.WriteString("code", code);
        json.WriteString("value", value);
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
