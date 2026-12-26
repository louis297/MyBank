using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE7 R9 and R10: the two operator routes of the single customer view, in the operator frame, and what is logged of them.</summary>
public sealed class SingleCustomerViewRouteTests : InterestFixture
{
    private const string Views = "/operator/core/single-customer-views";

    private static readonly Currency Usd = Currency.FromCode("USD");

    private OperatorRouteProgram? _program;

    private OperatorRouteProgram Program => _program ?? throw new InvalidOperationException("The test started no program.");

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task The_view_of_a_customer_and_the_page_that_has_it_are_read()
    {
        await Start(more: Usd);
        var (aroha, hemi) = (await Customer("Aroha Ngata"), await Customer("Hemi Walker"));
        var (held, dollars) = (await AccountOf(aroha, 1825m), await DollarsOf(aroha, 1000m));
        await CloseUpTo(Day(10));
        var old = await AccountOfCl();
        var ofCl = (await new AccountReading(AccountsStore.Contexts(Database.Core)).Read(old, CancellationToken.None))!.Customer;
        await StartTheProgram();

        const string Rule = "'protectionRule':'nzDcs','limit':{'amount':'100000.00','currency':'NZD'}";
        const string Zeros = "'total':{'amount':'0.00','currency':'NZD'},'cover':{'amount':'0.00','currency':'NZD'},'excess':{'amount':'0.00','currency':'NZD'}";
        var protectedOne =
            $$"""{'accountNumber':'{{held}}','productCode':'{{Snzd}}','state':'open','balance':{'amount':'1825.00','currency':'NZD'},""" +
            """'accruedInterest':{'amount':'1.64250000','currency':'NZD'},'accruedThroughDate':'2026-11-09','protected':true,""" +
            """'principal':{'amount':'1825.00','currency':'NZD'},'interest':{'amount':'1.64','currency':'NZD'},'protectedAmount':{'amount':'1826.64','currency':'NZD'}}""";
        var other =
            $$"""{'accountNumber':'{{dollars.Account}}','productCode':'{{dollars.Product}}','state':'open','balance':{'amount':'1000.00','currency':'USD'},""" +
            """'accruedInterest':{'amount':'0.45000000','currency':'USD'},'accruedThroughDate':'2026-11-09','protected':false,'notProtectedReason':'foreignCurrency'}""";
        var ofAroha =
            $"'customerNumber':'{aroha}','customerKind':'person','customerName':'Aroha Ngata','accounts':[{protectedOne},{other}],'protectedDeposits':1," +
            """'total':{'amount':'1826.64','currency':'NZD'},'cover':{'amount':'1826.64','currency':'NZD'},'excess':{'amount':'0.00','currency':'NZD'}""";
        var ofHemi = $"'customerNumber':'{hemi}','customerKind':'person','customerName':'Hemi Walker','accounts':[],'protectedDeposits':0,{Zeros}";

        // An account with no product and no accrual.
        var ofTheOld =
            $"'customerNumber':'{ofCl}','customerKind':'person','customerName':'Customer of a test','accounts':[" +
            $$"""{'accountNumber':'{{old}}','state':'open','balance':{'amount':'0.00','currency':'NZD'},'accruedInterest':{'amount':'0.00000000','currency':'NZD'},""" +
            """'protected':true,'principal':{'amount':'0.00','currency':'NZD'},'interest':{'amount':'0.00','currency':'NZD'},'protectedAmount':{'amount':'0.00','currency':'NZD'}}],""" +
            $"'protectedDeposits':1,{Zeros}";

        await Reads(Of(aroha), $$"""{'outcome':'found',{{Rule}},{{ofAroha}}}""");
        await Reads(Of(hemi), $$"""{'outcome':'found',{{Rule}},{{ofHemi}}}""");
        await Reads($"{Views}/C000000", $$"""{'outcome':'found',{{Rule}},'views':[{{{ofAroha}}},{{{ofHemi}}},{{{ofTheOld}}}],'more':false}""");
        await Reads($"{Views}/{hemi}", $$"""{'outcome':'found',{{Rule}},'views':[{{{ofTheOld}}}],'more':false}""");
        await Reads($"{Views}/{ofCl}", $$"""{'outcome':'found',{{Rule}},'views':[],'more':false}""");
    }

    [Test]
    public async Task A_page_that_is_not_the_last_says_so_and_a_number_that_no_customer_has_is_an_unknown_customer()
    {
        await Start();
        for (var at = 0; at < 101; at++)
        {
            await CustomerWithNoTaxData();
        }

        await StartTheProgram();

        var (status, body) = await Program.Get($"{Views}/C000000");
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        using var page = JsonDocument.Parse(body);
        Assert.That((page.RootElement.GetProperty("views").GetArrayLength(), page.RootElement.GetProperty("more").GetBoolean()), Is.EqualTo((100, true)));
        await Reads("/operator/core/customers/C000004/single-customer-view", "{'outcome':'unknownCustomer'}");
    }

    [TestCase("C10001")]
    [TestCase("c100001")]
    [TestCase("100001")]
    public async Task A_customer_number_outside_its_form_answers_400_on_each_route(string number)
    {
        await Start();
        await StartTheProgram();

        foreach (var (path, value) in new[] { ($"/operator/core/customers/{number}/single-customer-view", "customerNumber"), ($"{Views}/{number}", "afterCustomerNumber") })
        {
            var (status, body) = await Program.Get(path);
            Assert.That(status, Is.EqualTo(HttpStatusCode.BadRequest), $"{path}: {body}");
            using var error = JsonDocument.Parse(body);
            Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
            Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{value}'"));
        }
    }

    [Test]
    public async Task No_log_entry_and_no_trace_holds_a_name_an_account_number_or_an_amount_of_a_view()
    {
        await Start();
        var customer = await Customer("Wiremu Parata");
        var account = await AccountOf(customer, 1825m);
        await CloseUpTo(Day(10));
        using var logs = new ListLoggerProvider();
        await StartTheProgram(logs);

        // Other tests run beside this one, so the test keeps the activities of its own trace alone.
        using var source = new ActivitySource($"Test {Guid.NewGuid()}");
        var stopped = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true, Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded, ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var trace = default(ActivityTraceId);
        using (var own = source.StartActivity("The requests of the test"))
        {
            trace = own!.TraceId;
            foreach (var path in new[] { Of(customer), $"{Views}/C000000" })
            {
                var (status, body) = await Program.Get(path);
                Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
                Assert.That(body, Does.Contain("Wiremu Parata").And.Contain(account.Value).And.Contain("1826.64").And.Contain("1.6425"));
            }
        }

        await Program.DisposeAsync();
        _program = null;
        var traced = stopped.Where(activity => activity.TraceId == trace)
            .SelectMany(activity => activity.TagObjects.Select(tag => $"{tag.Key}={tag.Value}").Concat(activity.Events.Select(its => its.Name)).Append(activity.DisplayName)).ToList();
        var logged = logs.Entries.Select(entry => entry.Message).ToList();
        Assert.That(logged, Has.Some.Contains("single-customer-view"), "the operator frame logs the request");
        Assert.That(traced, Has.Some.Contains("single-customer-view"), "the requests are traced");
        foreach (var held in new[] { "Wiremu", "Parata", account.Value, "1826.64", "1825", "1.64" })
        {
            Assert.That(logged.Concat(traced), Has.None.Contains(held), held);
        }
    }

    /// <summary>Holds that a path is answered with this body, which is written with ' for ".</summary>
    private async Task Reads(string path, string body) => Assert.That(await Program.Get(path), Is.EqualTo((HttpStatusCode.OK, body.Replace('\'', '"'))), path);

    private static string Of(CustomerNumber customer) => $"/operator/core/customers/{customer}/single-customer-view";

    private async Task StartTheProgram(ListLoggerProvider? logs = null) => _program = await OperatorRouteProgram.Start(Database.Core, Clock, logs);

    private Task<CustomerNumber> Customer(string name) => Database.OpenCustomer(new CustomerContent(CustomerKind.Person, CustomerName.Of(name)), Clock);

    private async Task<(AccountNumber Account, ProductCode Product)> DollarsOf(CustomerNumber customer, decimal amount)
    {
        var product = await Database.OpenProduct(Usd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of(Tier.Of(Money.Zero(Usd), AnnualRate.Of(1.825m))), clock: Clock);
        var account = await Database.OpenAccount(product, customer, Clock);
        await Credit(account, Money.Of(amount, Usd), await Database.OpenGlAccount(GlAccountType.Asset, Usd, clock: Clock));
        return (account, product);
    }
}
