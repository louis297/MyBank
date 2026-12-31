using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG3 R12, R13, R29 and R31: taking on customers that were kept elsewhere before.</summary>
public sealed class CustomersTakingOnTests : AccountsFixture
{
    private static readonly CustomerToTakeOn TheFirst = new(CustomerNumber.Of("C000001"), Aroha);
    private static readonly CustomerToTakeOn TheSecond = new(CustomerNumber.Of("C000002"), Kauri);
    private static readonly CustomerTakingOnAnswer TakenOn = new CustomerTakingOnAnswer.TakenOn();
    private static readonly CustomerTakingOnAnswer Already = new CustomerTakingOnAnswer.AlreadyTakenOn();
    private static readonly CustomerTakingOnAnswer OfTheCore = new CustomerTakingOnAnswer.Refused(new CustomerTakingOnRefusal.CustomerNumberOfTheCore());
    private static readonly CustomerTakingOnAnswer Used = new CustomerTakingOnAnswer.Refused(new CustomerTakingOnRefusal.CustomerNumberUsed());

    private ListLogger<CustomersTakingOn> Log { get; } = new();

    [Test]
    public void The_request_id_of_a_customer_that_is_taken_on_has_its_customer_number() =>
        Assert.That(() => TakingOnRequestIds.OfACustomer(CustomerNumber.Of("C000001")).Value, Is.EqualTo("TKO-C-C000001"));

    [Test]
    public async Task Customers_are_taken_on_with_the_numbers_that_they_had()
    {
        await InFastForward();

        Assert.That(await TakeOn([TheFirst, TheSecond], batch: 7), Is.EqualTo(new[] { TakenOn, TakenOn }));

        foreach (var customer in new[] { TheFirst, TheSecond })
        {
            var read = await Reading.Read(customer.Number, CancellationToken.None);
            Assert.That(read, Is.Not.Null);
            Assert.That(
                (read!.Number, read.Content, read.OpenedOn, read.OpenedBy, read.OpenedAt, read.TakenOnBatch),
                Is.EqualTo((customer.Number, customer.Content, First, "load", Afternoon, BatchNumber.Of(7))));
            Assert.That(read.Accounts, Is.Empty);
        }

        Assert.That(
            (await CustomerRows(RequestId.Of("TKO-C-C000001"), RequestId.Of("TKO-C-C000002"))).Select(row => row.CustomerNumber), Is.EqualTo(new[] { "C000001", "C000002" }));
        Assert.That(await Count(NumberSeries.Customer), Is.Zero, "no number was issued");
        Assert.That(Logged(), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Took customers on for the batch 7, which load asked for: 2 taken on, 0 taken on already, 0 refused."),
        }));
    }

    [Test]
    public async Task A_customer_that_the_core_opened_is_read_with_no_batch()
    {
        await InFastForward();
        Assert.That(await TakeOn([TheFirst]), Is.EqualTo(new[] { TakenOn }));

        Assert.That((await Reading.Read(await Customer(), CancellationToken.None))!.TakenOnBatch, Is.Null);
    }

    [Test]
    public async Task The_same_customers_again_are_told_so_whichever_batch_brings_them_and_whoever_asks()
    {
        await InFastForward();
        await TakeOn([TheFirst, TheSecond]);
        var before = await Rows();

        Assert.That(await TakeOn([TheFirst, TheSecond]), Is.EqualTo(new[] { Already, Already }));
        Assert.That(await TakeOn([TheSecond, TheFirst], batch: 2, askedBy: "another"), Is.EqualTo(new[] { Already, Already }));

        Assert.That(await Rows(), Is.EqualTo(before));
        Assert.That(Logged()[^1], Is.EqualTo((LogLevel.Information, "Took customers on for the batch 2, which another asked for: 0 taken on, 2 taken on already, 0 refused.")));
    }

    [Test]
    public async Task A_customer_number_that_another_customer_has_is_refused_and_the_others_are_taken_on()
    {
        await InFastForward();
        await TakeOn([TheFirst, TheSecond]);

        var answers = await TakeOn(
        [
            TheFirst with { Content = Aroha with { Name = CustomerName.Of("Aroha Ngaata") } },
            new(CustomerNumber.Of("C000003"), Aroha),
            TheSecond with { Content = Kauri with { Kind = CustomerKind.Person } },
            new(CustomerNumber.Of("C000004"), Kauri),
        ]);

        Assert.That(answers, Is.EqualTo(new[] { Used, TakenOn, Used, TakenOn }));
        Assert.That((await Reading.Read(TheFirst.Number, CancellationToken.None))!.Content, Is.EqualTo(Aroha));
        Assert.That(await Rows(), Has.Count.EqualTo(4));
        Assert.That(Logged()[1..], Is.EqualTo(new[]
        {
            (LogLevel.Information, "Took customers on for the batch 1, which load asked for: 2 taken on, 0 taken on already, 2 refused."),
            (LogLevel.Warning, "Refused to take on the customer C000001: customerNumberUsed."),
            (LogLevel.Warning, "Refused to take on the customer C000002: customerNumberUsed."),
        }));
        Assert.That(Logged().Select(entry => entry.Message), Has.None.Contains("Aroha"), "no entry holds a name");
    }

    [Test]
    public async Task A_customer_number_that_is_the_cores_to_issue_is_refused_whether_or_not_a_customer_has_it()
    {
        await InFastForward();
        var opened = await Customer();
        Assert.That(opened.Value, Is.EqualTo("C100001"));

        Assert.That(await TakeOn([new(opened, Aroha), new(CustomerNumber.Of("C100002"), Aroha), TheFirst]), Is.EqualTo(new[] { OfTheCore, OfTheCore, TakenOn }));

        Assert.That(Logged()[1..], Is.EqualTo(new[]
        {
            (LogLevel.Information, "Refused to take on the customer C100001: customerNumberOfTheCore."),
            (LogLevel.Information, "Refused to take on the customer C100002: customerNumberOfTheCore."),
        }));
    }

    [Test]
    public async Task One_customer_number_twice_in_a_page_is_taken_on_once()
    {
        await InFastForward();

        Assert.That(await TakeOn([TheFirst, TheFirst, TheFirst with { Content = Kauri }]), Is.EqualTo(new[] { TakenOn, Already, Used }));
        Assert.That(await Rows(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_account_is_opened_for_a_customer_that_was_taken_on_with_a_number_that_the_core_issues()
    {
        await InFastForward();
        var customer = await Database.TakeOnCustomer("C000001", clock: Clock);

        Assert.That(await Account(new AccountContent(customer, await Product())), Is.EqualTo(AccountNumber.Of("99-0001-0500007-000")));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_taken_on()
    {
        await InFastForward();
        await StartAlone();

        Assert.That(await Outcome([TheFirst]), Is.EqualTo(new TakeCustomersOnOutcome.TryAgainLater()));

        Assert.That(await Rows(), Is.Empty);
        Assert.That(Log.Entries, Is.Empty);
    }

    [Test]
    public async Task A_page_has_1_to_500_customers()
    {
        await InFastForward();
        CustomerToTakeOn[] Page(int length) => [.. Enumerable.Range(1, length).Select(at => new CustomerToTakeOn(CustomerNumber.Of($"C{at:D6}"), Aroha))];

        Assert.That(() => TakeOn([]), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => TakeOn(Page(501)), Throws.InstanceOf<ArgumentException>());
        Assert.That(await Rows(), Is.Empty);

        Assert.That(await TakeOn(Page(500)), Has.Length.EqualTo(500).And.All.EqualTo(TakenOn));
    }

    [Test]
    public async Task Of_two_at_once_that_bring_one_customer_one_takes_it_on_and_the_other_is_told_so()
    {
        await InFastForward();
        using var meeting = new MeetingClock(Clock);

        var answers = await MeetingClock.Both(() => TakeOn([TheFirst], time: meeting), () => TakeOn([TheFirst, TheSecond], time: meeting));

        Assert.That(answers.Select(its => its[0]), Is.EquivalentTo(new[] { TakenOn, Already }));
        Assert.That(answers[1][1], Is.EqualTo(TakenOn));
        Assert.That(await Rows(), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task The_fixture_gives_a_customer_that_was_taken_on()
    {
        await InFastForward();

        Assert.That(async () => await Database.TakeOnCustomer("C000009", Kauri, Clock), Is.EqualTo(CustomerNumber.Of("C000009")));

        var read = (await Reading.Read(CustomerNumber.Of("C000009"), CancellationToken.None))!;
        Assert.That((read.Content, read.OpenedBy, read.TakenOnBatch), Is.EqualTo((Kauri, "test-fixture", TakingOnFixtures.Batch)));
    }

    private CustomerReading Reading => new(AccountsStore.Contexts(Database.Core));

    private Task<TakeCustomersOnOutcome> Outcome(CustomerToTakeOn[] customers, int batch = 1, string askedBy = "load", TimeProvider? time = null) =>
        new CustomersTakingOn(Transactions(), Taking, time ?? Clock, Log).TakeOn(BatchNumber.Of(batch), customers, AskedBy.Of(askedBy), CancellationToken.None);

    private async Task<CustomerTakingOnAnswer[]> TakeOn(CustomerToTakeOn[] customers, int batch = 1, string askedBy = "load", TimeProvider? time = null) =>
        await Outcome(customers, batch, askedBy, time) is TakeCustomersOnOutcome.Answered answered ? [.. answered.Answers] : [];

    /// <summary>Every customer with its take-on record.</summary>
    private async Task<List<string>> Rows()
    {
        await using var context = Context();
        var rows = await context.CustomersTakenOn.AsNoTracking()
            .Join(context.Customers, takenOn => takenOn.CustomerNumber, customer => customer.CustomerNumber, (takenOn, customer) => new { takenOn.BatchNumber, Customer = customer })
            .OrderBy(its => its.Customer.CustomerNumber)
            .ToListAsync();
        return rows.ConvertAll(its => $"{its.Customer.CustomerNumber} {its.Customer.Name} {its.Customer.OpenedBy} {its.BatchNumber}");
    }

    private (LogLevel Level, string Message)[] Logged() => [.. Log.Entries.Select(entry => (entry.Level, entry.Message))];
}
