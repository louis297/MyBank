using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG3 R20 and R30: a request id of a taking on is no operator's to give.</summary>
public sealed class RequestIdOfATakingOnTests : OperatorRouteFixture
{
    [TestCase("TKO-C-C000005", true)]
    [TestCase("TKO-1", true)]
    [TestCase("TKO", false)]
    [TestCase("TK0-1", false)]
    [TestCase("tko-1", false)]
    [TestCase("XTKO-1", false)]
    public void A_request_id_that_begins_with_TKO_and_a_hyphen_is_one_of_a_taking_on(string text, bool isOne) =>
        Assert.That(() => RequestId.Of(text).IsOfATakingOn, Is.EqualTo(isOne));

    [Test]
    public async Task The_routes_that_open_and_that_restrain_refuse_one_and_write_nothing()
    {
        await InFastForward();
        var requests = await Requests();
        await Start();
        var before = await Rows();

        foreach (var (route, body) in requests)
        {
            AssertInvalid(await Program.Post(route, body("TKO-1")), "requestId");
        }

        Assert.That(await Rows(), Is.EqualTo(before));
    }

    [Test]
    public async Task The_same_routes_take_a_request_id_that_only_looks_like_one([Values("TKO", "XTKO-1", "tko-1")] string request)
    {
        await InFastForward();
        var requests = await Requests();
        await Start();

        foreach (var (route, body) in requests)
        {
            Assert.That((await Program.Post(route, body(request))).Body, Does.Match("\"outcome\":\"(opened|placed)\""), route);
        }
    }

    /// <summary>What each of the four routes takes, with a request id left open. The holds come before the account freeze, which would stop them.</summary>
    private async Task<(string Route, Func<string, string> Body)[]> Requests()
    {
        var (customer, product, account) = (await Customer(), await Product(), await AccountWith(NzdOf(100m)));
        return
        [
            ("/operator/core/customers", id => $$"""{ "requestId": "{{id}}", "customerKind": "person", "name": "Aroha Ngata" }"""),
            ("/operator/core/accounts", id => $$"""{ "requestId": "{{id}}", "customerNumber": "{{customer}}", "productCode": "{{product}}" }"""),
            ("/operator/core/holds",
                id => $$"""{ "requestId": "{{id}}", "accountNumber": "{{account}}", "amount": { "amount": "1.00", "currency": "NZD" }, "reason": "Test hold" }"""),
            ("/operator/core/account-freezes", id => $$"""{ "requestId": "{{id}}", "accountNumber": "{{account}}", "blocks": "debits", "reason": "Test freeze" }"""),
        ];
    }

    private async Task<(int Customers, int Accounts, int Holds, int Freezes)> Rows()
    {
        await using var context = Context();
        return (await context.Customers.CountAsync(), await context.Accounts.CountAsync(), await context.Holds.CountAsync(), await context.AccountFreezes.CountAsync());
    }
}
