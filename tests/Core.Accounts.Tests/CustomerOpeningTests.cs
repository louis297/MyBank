using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R7, R14 and R15: opening a customer.</summary>
public sealed class CustomerOpeningTests : AccountsFixture
{
    [Test]
    public async Task A_customer_is_opened_with_the_next_number_the_business_date_the_name_of_who_asks_and_the_time()
    {
        await InFastForward();
        var (person, organisation) = (NewRequest(), NewRequest());

        Assert.That(await OpenCustomer(person, Aroha), Is.EqualTo(Opened("C100001")));

        var row = (await CustomerRows(person)).Single();
        Assert.That(
            (row.CustomerNumber, row.CustomerKind, row.Name, row.OpenedOn, row.OpenedBy, row.OpenedAt, row.RequestId),
            Is.EqualTo(("C100001", CustomerKind.Person, "Aroha Ngata", First, "local", Afternoon, person.Value)));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1));

        Assert.That(await OpenCustomer(organisation, Kauri), Is.EqualTo(Opened("C100002")));
        Assert.That((await CustomerRows(organisation)).Single().CustomerKind, Is.EqualTo(CustomerKind.Organisation));
        Assert.That((await Count(NumberSeries.Customer), await Count(NumberSeries.Account)), Is.EqualTo((2, 0)));
        Assert.That(CustomerLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Opened the customer C100001, person, for the request {person}, which local sent."),
            (LogLevel.Information, $"Opened the customer C100002, organisation, for the request {organisation}, which local sent."),
        }));
    }

    [Test]
    public async Task The_same_request_again_is_told_the_number_that_the_first_was_given()
    {
        await InFastForward();
        var request = NewRequest();
        await OpenCustomer(request, Aroha);
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await OpenCustomer(request, Aroha), Is.EqualTo(AlreadyOpened("C100001")));
        Assert.That(await OpenCustomer(request, Aroha, "another"), Is.EqualTo(AlreadyOpened("C100001")), "who asks is not content");

        var row = (await CustomerRows(request)).Single();
        Assert.That((row.OpenedBy, row.OpenedAt), Is.EqualTo(("local", Afternoon)));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1));
        Assert.That(CustomerLog.Entries, Has.Count.EqualTo(1), "a repeat logs nothing");
    }

    [Test]
    public async Task A_request_id_with_other_content_is_reused_and_nothing_is_written()
    {
        await InFastForward();
        var request = NewRequest();
        await OpenCustomer(request, Aroha);

        foreach (var other in new[] { Aroha with { Name = CustomerName.Of("aroha ngata") }, Aroha with { Kind = CustomerKind.Organisation } })
        {
            var before = CustomerLog.Entries.Count;

            Assert.That(await OpenCustomer(request, other, "another"), Is.EqualTo(new OpenCustomerOutcome.RequestIdReused()), $"{other}");

            Assert.That(CustomerLog.Entries.Skip(before).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Warning, $"another sent the request id {request} again, to open a customer. It opened one with other content."),
            }));
        }

        Assert.That((await CustomerRows(request)).Single().Content(), Is.EqualTo(Aroha));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1));
    }

    [Test]
    public async Task Of_two_at_once_with_one_request_id_one_opens_the_customer_and_the_other_is_told_its_number()
    {
        await InFastForward();
        var request = NewRequest();

        var outcomes = await AtOnce(NumberSeries.Customer, () => OpenCustomer(request, Aroha, lockTimeout: Patient), () => OpenCustomer(request, Aroha, "another", Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened("C100001"), AlreadyOpened("C100001") }));
        Assert.That(await CustomerRows(request), Has.Count.EqualTo(1));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1));
        Assert.That(CustomerLog.Entries, Has.Count.EqualTo(1), "the one that was run once more logged nothing");
    }

    [Test]
    public async Task Two_at_once_with_two_request_ids_get_two_numbers()
    {
        await InFastForward();
        var (one, other) = (NewRequest(), NewRequest());

        var outcomes = await AtOnce(NumberSeries.Customer, () => OpenCustomer(one, Aroha, lockTimeout: Patient), () => OpenCustomer(other, Aroha, lockTimeout: Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened("C100001"), Opened("C100002") }));
        Assert.That(await CustomerRows(one, other), Has.Count.EqualTo(2));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(2));
    }

    [Test]
    public async Task An_opening_that_lost_a_lock_once_is_run_once_more_and_opens_and_logs_once()
    {
        await InFastForward();
        var request = NewRequest();
        await using var held = await HeldForOneRun.Take(Database, "core.Customer", Clock);

        Assert.That(await OpenCustomer(request, Aroha, lockTimeout: Brief, time: held), Is.EqualTo(Opened("C100001")));

        Assert.That(held.Reads, Is.EqualTo(2), "the first run lost the lock, and the second did not");
        Assert.That(await CustomerRows(request), Has.Count.EqualTo(1));
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1), "the first run used up no number");
        Assert.That(CustomerLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_opened_and_a_repeat_is_answered()
    {
        await InFastForward();
        var (before, during) = (NewRequest(), NewRequest());
        await OpenCustomer(before, Aroha);
        await StartAlone();

        Assert.That(await OpenCustomer(during, Kauri), Is.EqualTo(new OpenCustomerOutcome.TryAgainLater()));
        Assert.That(await OpenCustomer(before, Aroha), Is.EqualTo(AlreadyOpened("C100001")));
        Assert.That(await OpenCustomer(before, Kauri), Is.EqualTo(new OpenCustomerOutcome.RequestIdReused()));

        Assert.That(await CustomerRows(during), Is.Empty);
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(1));
    }

    [Test]
    public async Task A_core_with_no_business_date_opens_no_customer()
    {
        await Empty();
        var request = NewRequest();

        Assert.That(await OpenCustomer(request, Aroha), Is.EqualTo(new OpenCustomerOutcome.TryAgainLater()));

        Assert.That(await CustomerRows(request), Is.Empty);
        Assert.That(await Count(NumberSeries.Customer), Is.Zero);
        Assert.That(CustomerLog.Entries, Is.Empty);
    }

    [Test]
    public async Task After_the_last_number_an_opening_is_refused_and_uses_nothing_up()
    {
        await InFastForward();
        await SetCount(NumberSeries.Customer, 899_998);
        var (last, next) = (NewRequest(), NewRequest());
        var refused = new OpenCustomerOutcome.Refused(new OpeningRefusal.NoCustomerNumberLeft());

        Assert.That(await OpenCustomer(last, Aroha), Is.EqualTo(Opened("C999999")));
        Assert.That(await OpenCustomer(next, Kauri), Is.EqualTo(refused));
        Assert.That(await OpenCustomer(next, Kauri), Is.EqualTo(refused), "a refusal is not remembered");

        Assert.That(refused.Reason.Word, Is.EqualTo("noCustomerNumberLeft"));
        Assert.That(await CustomerRows(next), Is.Empty);
        Assert.That(await Count(NumberSeries.Customer), Is.EqualTo(899_999));
        Assert.That(CustomerLog.Entries.Skip(1).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(Enumerable.Repeat(
            (LogLevel.Information, $"Refused to open a customer for the request {next}: noCustomerNumberLeft."), 2)));
    }

    [Test]
    public async Task Two_customers_of_the_shared_core_have_two_numbers_of_the_form()
    {
        await OnTheSharedDatabase();

        var numbers = new List<string>();
        foreach (var content in new[] { Aroha, Kauri })
        {
            var outcome = await OpenCustomer(NewRequest(), content);
            Assert.That(outcome, Is.InstanceOf<OpenCustomerOutcome.Opened>());
            numbers.Add(((OpenCustomerOutcome.Opened)outcome).Number.Value);
        }

        Assert.That(numbers, Is.Unique);
        Assert.That(numbers, Has.All.Match("^C[0-9]{6}$"));
    }

    [Test]
    public async Task No_entry_of_the_log_holds_the_name_of_a_customer()
    {
        await InFastForward();
        var request = NewRequest();
        await OpenCustomer(request, Aroha);
        await OpenCustomer(request, Kauri);
        await SetCount(NumberSeries.Customer, 899_999);
        await OpenCustomer(NewRequest(), Kauri);

        Assert.That(CustomerLog.Entries, Has.Count.EqualTo(3));
        Assert.That(CustomerLog.Entries.Select(entry => entry.Message), Has.None.Contains("Aroha").And.None.Contains("Kauri"));
    }

    private static OpenCustomerOutcome Opened(string number) => new OpenCustomerOutcome.Opened(CustomerNumber.Of(number));

    private static OpenCustomerOutcome AlreadyOpened(string number) => new OpenCustomerOutcome.AlreadyOpened(CustomerNumber.Of(number));
}
