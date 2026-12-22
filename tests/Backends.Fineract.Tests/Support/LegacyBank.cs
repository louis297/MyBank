using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MyBank.TestSupport.Fineract;

/// <summary>A transaction as Fineract's search gives it, which is another path than the journal the adapter reads.</summary>
public sealed record SearchedTransaction(long Id, string Type, decimal Amount, DateOnly Date, DateOnly SubmittedOn, bool Reversed);

/// <summary>
/// The real Fineract a legacy-bank check runs against (CH9 R36 and R37), and the check's own requests to it. Without its
/// two variables the check is skipped, with a reason that names the one that is missing. A check that writes needs a
/// third (CH4 R51); any other sends nothing but GET.
/// </summary>
public sealed class LegacyBank : IDisposable
{
    public const string AddressVariable = "MYBANK_TEST_FINERACT";
    public const string PasswordVariable = "MYBANK_TEST_FINERACT_PASSWORD";

    public const string WritesVariable = "MYBANK_TEST_FINERACT_WRITES";

    /// <summary>The tenant and the user that LG1 sets up.</summary>
    public const string Tenant = "default";
    public const string User = "mifos";

    /// <summary>The six accounts of the corporate customers, the same in every legacy bank (LG3 R6).</summary>
    public static readonly IReadOnlyList<(string Number, string Currency)> CorporateAccounts =
    [
        ("99-0001-0000002-000", "NZD"), ("99-0001-0000002-001", "USD"),
        ("99-0001-0000010-000", "NZD"), ("99-0001-0000010-001", "USD"),
        ("99-0001-0000029-000", "NZD"), ("99-0001-0000029-001", "USD"),
    ];

    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(60) };

    private LegacyBank(string address, string password)
    {
        Address = address.TrimEnd('/');
        Password = password;
    }

    /// <summary>The base address of Fineract's API, with no slash at its end.</summary>
    public string Address { get; }

    public string Password { get; }

    /// <summary>The legacy bank the two variables name. Skips the test when one of them has no value.</summary>
    public static LegacyBank Open()
    {
        var address = Environment.GetEnvironmentVariable(AddressVariable);
        if (string.IsNullOrEmpty(address))
        {
            Assert.Ignore($"A legacy-bank check: {AddressVariable} names no Fineract.");
        }

        var password = Environment.GetEnvironmentVariable(PasswordVariable);
        if (string.IsNullOrEmpty(password))
        {
            Assert.Ignore($"A legacy-bank check: {PasswordVariable} holds no password for the Fineract that {AddressVariable} names.");
        }

        return new LegacyBank(address!, password!);
    }

    /// <summary>The legacy bank for a check that writes to it. Skips the test also when the third variable does not hold yes.</summary>
    public static LegacyBank OpenToWrite()
    {
        var bank = Open();
        if (Environment.GetEnvironmentVariable(WritesVariable) != "yes")
        {
            bank.Dispose();
            Assert.Ignore($"A legacy-bank check that writes to Fineract: {WritesVariable} does not hold yes.");
        }

        return bank;
    }

    /// <summary>One GET, with its status and its body.</summary>
    public Task<(int Status, JsonElement Body)> Send(string path, string tenant = Tenant, string? password = null) =>
        Send(new HttpRequestMessage(HttpMethod.Get, Address + path), tenant, password);

    /// <summary>One POST of a check that writes, with its status and its body.</summary>
    public Task<(int Status, JsonElement Body)> Post(string path, string json) =>
        Send(new HttpRequestMessage(HttpMethod.Post, Address + path) { Content = new StringContent(json, Encoding.UTF8, "application/json") }, Tenant, null);

    private async Task<(int Status, JsonElement Body)> Send(HttpRequestMessage request, string tenant, string? password)
    {
        using var sent = request;
        request.Headers.Add("Fineract-Platform-TenantId", tenant);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{User}:{password ?? Password}")));
        using var response = await _client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        return ((int)response.StatusCode, body.RootElement.Clone());
    }

    public async Task<DateOnly> BusinessDate() =>
        Date((await Get("/businessdate")).EnumerateArray().Single(entry => entry.GetProperty("type").GetString() == "BUSINESS_DATE").GetProperty("date"));

    /// <summary>The <c>summary.accountBalance</c> of an account.</summary>
    public async Task<decimal> Balance(string number) =>
        (await Get("/savingsaccounts/external-id/" + number)).GetProperty("summary").GetProperty("accountBalance").GetDecimal();

    /// <summary>Every transaction of an account, by id, with Fineract's search.</summary>
    public async Task<IReadOnlyList<SearchedTransaction>> Transactions(string number)
    {
        var found = new List<SearchedTransaction>();
        for (var page = 0; ; page++)
        {
            // The offset of the search is a page number, and not a count of transactions.
            var answer = await Get(string.Create(
                CultureInfo.InvariantCulture, $"/savingsaccounts/external-id/{number}/transactions/search?offset={page}&limit=200&orderBy=id&sortOrder=ASC"));
            var before = found.Count;
            found.AddRange(answer.GetProperty("content").EnumerateArray().Select(Read));
            if (found.Count == before || found.Count >= answer.GetProperty("total").GetInt32())
            {
                Assert.That(found, Has.Count.EqualTo(answer.GetProperty("total").GetInt32()), $"the search did not give every transaction of {number}");
                return found;
            }
        }
    }

    public void Dispose() => _client.Dispose();

    private static SearchedTransaction Read(JsonElement transaction) => new(
        transaction.GetProperty("id").GetInt64(),
        transaction.GetProperty("transactionType").GetProperty("code").GetString()!.Replace("savingsAccountTransactionType.", string.Empty, StringComparison.Ordinal),
        transaction.GetProperty("amount").GetDecimal(),
        Date(transaction.GetProperty("date")),
        Date(transaction.GetProperty("submittedOnDate")),
        transaction.GetProperty("reversed").GetBoolean());

    private static DateOnly Date(JsonElement parts) => new(parts[0].GetInt32(), parts[1].GetInt32(), parts[2].GetInt32());

    private async Task<JsonElement> Get(string path)
    {
        var (status, body) = await Send(path);
        Assert.That(status, Is.EqualTo(200), path);
        return body;
    }
}
