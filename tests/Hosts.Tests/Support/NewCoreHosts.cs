using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>The two hosts of a test of the new core, and what the test asks at the operator listener of bank-api.</summary>
internal static class NewCoreHosts
{
    /// <summary>A client of the operator listener of bank-api, with the credential of the operator ana.</summary>
    public static HttpClient Listener(int operatorPort) => OperatorListenerTests.Client(operatorPort, "ana0123456789abcdefghijklmnopqrstuvw");

    public static HostProcess StartApi(TestDatabase database, int operatorPort)
    {
        var variables = OperatorListenerTests.Variables(database, operatorPort);
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    /// <summary>bank-worker, which looks every second for a business date to close.</summary>
    public static HostProcess StartWorker(TestDatabase database)
    {
        var variables = Variables.Of(database);
        variables["Core__Eod__Interval"] = "00:00:01";
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    /// <summary>Sends a body to a route, and gives its answer.</summary>
    public static async Task<string> Ask(HttpClient listener, string path, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await listener.PostAsync(path, content);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Reads a route, which answers 200.</summary>
    public static async Task<string> Read(HttpClient listener, string path)
    {
        using var response = await listener.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    /// <summary>What a route gives, once it is as expected, or after 30 seconds.</summary>
    public static async Task<string> Once(HttpClient listener, string path, Func<string, bool> expected)
    {
        for (var n = 0; ; n++)
        {
            var body = await Read(listener, path);
            if (expected(body) || n == 150)
            {
                return body;
            }

            await Task.Delay(200);
        }
    }

    /// <summary>The text of a field of an answer, or null when it has none.</summary>
    public static string? Text(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty(field, out var value) ? value.GetString() : null;
    }
}
