using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MyBank.FineractStandIn.Tests.Support;

/// <summary>Calls a stand-in as the adapter does, for the tests of the stand-in itself.</summary>
internal sealed class Caller : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly Uri _base;

    public Caller(StandIn standIn, string? tenant = "default", string? password = null)
    {
        _base = standIn.BaseAddress;
        if (tenant is not null)
        {
            _http.DefaultRequestHeaders.Add("Fineract-Platform-TenantId", tenant);
        }

        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{standIn.User}:{password ?? standIn.Password}")));
    }

    public async Task<(int Status, JsonElement Body)> Send(string pathAndQuery, HttpMethod? method = null, string? json = null, CancellationToken token = default)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, _base.AbsoluteUri + pathAndQuery);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await _http.SendAsync(request, token);
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return ((int)response.StatusCode, body.RootElement.Clone());
    }

    /// <summary>A booking, as the adapter sends one (CH4 R38). A member that is given as null is left out.</summary>
    public Task<(int Status, JsonElement Body)> Write(
        string command, string amount, string? externalId = null, string number = Bank.Number, string date = "2026-12-06", string? paymentType = "1", CancellationToken token = default) =>
        Send(
            $"/savingsaccounts/external-id/{number}/transactions?command={command}",
            HttpMethod.Post,
            "{" + string.Join(',', new[]
            {
                $"\"transactionDate\":\"{date}\"",
                $"\"transactionAmount\":{amount}",
                paymentType is null ? null : $"\"paymentTypeId\":{paymentType}",
                externalId is null ? null : $"\"externalId\":\"{externalId}\"",
                "\"dateFormat\":\"yyyy-MM-dd\"",
                "\"locale\":\"en\"",
            }.OfType<string>()) + "}",
            token);

    /// <summary>The error codes of a refusal: the one at the top, and those of its entries.</summary>
    public static string[] Codes(JsonElement refusal) =>
    [
        Code(refusal),
        .. refusal.TryGetProperty("errors", out var entries) ? entries.EnumerateArray().Select(Code) : [],
    ];

    private static string Code(JsonElement element) =>
        element.TryGetProperty("userMessageGlobalisationCode", out var code) ? code.GetString()! : "none";

    public async Task<JsonElement> Get(string pathAndQuery)
    {
        var (status, body) = await Send(pathAndQuery);
        Assert.That(status, Is.EqualTo(200), body.GetRawText());
        return body;
    }

    public Task<JsonElement> Account(string number) => Get($"/savingsaccounts/external-id/{number}");

    public static string JournalPath(long savings, long gl, int offset, int limit, bool details = true) =>
        $"/journalentries?savingsId={savings}&glAccountId={gl}&orderBy=id&sortOrder=ASC&offset={offset}&limit={limit}" + (details ? "&transactionDetails=true" : string.Empty);

    /// <summary>The entries of a journal, each as "id transaction side amount transactionDate submittedOnDate type".</summary>
    public async Task<IReadOnlyList<string>> Journal(StandInAccount account, long gl = 3, int offset = 0, int limit = 200) =>
    [
        .. (await Get(JournalPath(account.Id, gl, offset, limit))).GetProperty("pageItems").EnumerateArray().Select(entry => string.Join(
            ' ',
            entry.GetProperty("id").GetRawText(),
            entry.GetProperty("transactionId").GetString(),
            entry.GetProperty("entryType").GetProperty("value").GetString(),
            entry.GetProperty("amount").GetRawText(),
            entry.GetProperty("transactionDate").GetRawText(),
            entry.GetProperty("submittedOnDate").GetRawText(),
            entry.GetProperty("transactionDetails").GetProperty("transactionType").GetProperty("code").GetString()!["savingsAccountTransactionType.".Length..])),
    ];

    public async Task<string> Balance(StandInAccount account) =>
        (await Account(account.AccountNumber)).GetProperty("summary").GetProperty("accountBalance").GetRawText();

    public void Dispose() => _http.Dispose();
}
