using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyBank.Hosts.Tests.Support;

/// <summary>The credential of a corporate customer, issued through the operator route of a bank-api under test (CH7 R20).</summary>
internal static class Credentials
{
    /// <summary>Issues a credential to a corporate customer that is there, and gives back its secret.</summary>
    public static async Task<string> Issue(HttpClient listener, string customer)
    {
        using var response = await listener.PostAsJsonAsync(
            $"/operator/channels/corporate-customers/{customer}/credentials", new { requestId = Guid.NewGuid().ToString("N") });
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);
        Assert.That(body.RootElement.TryGetProperty("secret", out var secret), Is.True, "no credential was issued");
        return secret.GetString()!;
    }

    /// <summary>The same, and every later request of the host's client presents the secret.</summary>
    public static async Task<string> LetIn(this HostProcess api, HttpClient listener, string customer)
    {
        var secret = await Issue(listener, customer);
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return secret;
    }
}
