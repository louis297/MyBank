using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Platform;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R12 to R14, R23 and R24: setting the tax data of a customer, and reading it.</summary>
public sealed class TaxDataTests : InterestFixture
{
    private const string Aroha = "49091850";
    private static readonly CustomerNumber Nobody = CustomerNumber.Of("C999999");

    [Test]
    public async Task Tax_data_is_set_from_the_business_date_and_holds_at_once()
    {
        await Start();
        await CloseUpTo(Day(5));
        var customer = await CustomerWithNoTaxData();

        Assert.That(await SetTaxData(customer, Day(5), Given(Aroha, 17.5m), TaxDataRequestId.Of("TD-1")), Is.EqualTo(Set(1)));

        var its = (await TaxDataOf(customer))!;
        Assert.That((its.Customer, its.Kind, its.TaxRule), Is.EqualTo((customer, CustomerKind.Person, "nzRwt")));
        Assert.That(its.Records, Is.EqualTo(new[]
        {
            (new CustomerTaxData(TaxDataNumber.Of(1), Day(5), Given(Aroha, 17.5m), Day(5), "ana", Clock.GetUtcNow()), (TaxDataSpan)new TaxDataSpan.NothingEndsIt()),
        }));
        Assert.That((its.HoldsNow, its.Now), Is.EqualTo((TaxDataNumber.Of(1), TaxTreatment.At(Treatment.ChosenRate, TaxRate.Of(17.5m)))));
        Assert.That(TaxDataLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information,
                $"Set the tax data of the customer {customer}: the record 1 holds from 2026-11-05, for the request TD-1, which ana sent. Tax number given: True. Rate chosen: True. Exempt: False."),
        }));
    }

    [Test]
    public async Task The_same_request_again_is_already_set_on_any_later_day_and_while_a_date_is_closing()
    {
        await Start();
        var (customer, request) = (await CustomerWithNoTaxData(), TaxDataRequestId.Of("TD-1"));
        Assert.That(await Ask(), Is.EqualTo(Set(1)));

        Assert.That(await Ask(), Is.EqualTo(AlreadySet(1)));
        await CloseUpTo(Day(3));
        Assert.That(await Ask(), Is.EqualTo(AlreadySet(1)), "its date has closed");
        await StartTheClose(Day(3));
        Assert.That(await Ask(), Is.EqualTo(AlreadySet(1)), "while the date is closing");

        Assert.That((await TaxDataOf(customer))!.Records, Has.Count.EqualTo(1));

        Task<SetTaxDataOutcome> Ask() => SetTaxData(customer, First, Given(Aroha, 17.5m), request);
    }

    [Test]
    public async Task Other_content_under_a_request_id_that_was_used_is_told_so()
    {
        await Start();
        var (customer, another, request) = (await CustomerWithNoTaxData(), await CustomerWithNoTaxData(), TaxDataRequestId.Of("TD-1"));
        Assert.That(await SetTaxData(customer, First, Given(Aroha, 17.5m), request), Is.EqualTo(Set(1)));

        foreach (var (whose, from, taxData) in new[]
        {
            (another, First, Given(Aroha, 17.5m)), (customer, Day(2), Given(Aroha, 17.5m)), (customer, First, Given("35901981", 17.5m)), (customer, First, Given(Aroha, 33m)),
            (customer, First, Given(Aroha, 17.5m, exempt: true)),
        })
        {
            Assert.That(await SetTaxData(whose, from, taxData, request), Is.EqualTo(new SetTaxDataOutcome.RequestIdReused()));
        }

        Assert.That(
            TaxDataLog.At(LogLevel.Warning).Select(entry => entry.Message),
            Is.EqualTo(Enumerable.Repeat("ana sent the request id TD-1 again, to set tax data. It set other tax data.", 5)), "one entry for each");
    }

    /// <summary>R13: a change is dated ahead, holds from its date on, and is taken back by another before that date has come.</summary>
    [Test]
    public async Task A_later_change_holds_from_its_date_and_one_that_was_typed_wrongly_is_replaced()
    {
        var first = BusinessDate.Of(2026, 12, 12);
        var later = BusinessDate.Of(2026, 12, 15);
        await Start(first);
        var customer = await CustomerWithNoTaxData();
        Assert.That(await SetTaxData(customer, first, Given(Aroha, 17.5m)), Is.EqualTo(Set(1)));

        Assert.That(await SetTaxData(customer, later, Given(Aroha, 33m)), Is.EqualTo(Set(2)));
        Assert.That(await Stands(customer), Is.EqualTo(new (int, TaxDataSpan)[] { (1, new TaxDataSpan.HoldsTo(BusinessDate.Of(2026, 12, 14))), (2, new TaxDataSpan.NothingEndsIt()) }));
        Assert.That((await TaxDataOf(customer))!.HoldsNow, Is.EqualTo(TaxDataNumber.Of(1)));

        Assert.That(await SetTaxData(customer, later, Given(Aroha, 30m)), Is.EqualTo(Set(3)));
        Assert.That(await Stands(customer), Is.EqualTo(new (int, TaxDataSpan)[]
        {
            (1, new TaxDataSpan.HoldsTo(BusinessDate.Of(2026, 12, 14))), (2, new TaxDataSpan.ReplacedBy(TaxDataNumber.Of(3))), (3, new TaxDataSpan.NothingEndsIt()),
        }));

        await CloseUpTo(later);
        var its = (await TaxDataOf(customer))!;
        Assert.That((its.HoldsNow, its.Now), Is.EqualTo((TaxDataNumber.Of(3), TaxTreatment.At(Treatment.ChosenRate, TaxRate.Of(30m)))));
    }

    [Test]
    public async Task What_cannot_be_set_is_refused_and_uses_up_nothing()
    {
        await Start();
        await CloseUpTo(Day(2));
        var (customer, request) = (await CustomerWithNoTaxData(), NewTaxDataRequest());

        Assert.That(await SetTaxData(Nobody, Day(2), Given(Aroha), request), Is.EqualTo(Refused(new TaxDataRefusal.UnknownCustomer())));
        Assert.That(await SetTaxData(Nobody, First, Given(Aroha), request), Is.EqualTo(Refused(new TaxDataRefusal.UnknownCustomer())), "before the date is looked at");
        Assert.That(await SetTaxData(customer, First, Given(Aroha), request), Is.EqualTo(Refused(new TaxDataRefusal.BeforeBusinessDate(Day(2)))));
        Assert.That(await SetTaxData(customer, First, Given(Aroha, 28m), request), Is.EqualTo(Refused(new TaxDataRefusal.BeforeBusinessDate(Day(2)))), "before the rule is asked");
        Assert.That(await SetTaxData(customer, Day(2), Given(Aroha, 28m), request), Is.EqualTo(Refused(new TaxDataRefusal.NotAllowed("rateNotOffered"))));
        Assert.That(await SetTaxData(customer, Day(2), Given(null, 33m), request), Is.EqualTo(Refused(new TaxDataRefusal.NotAllowed("rateWithoutTaxNumber"))));

        Assert.That((await TaxDataOf(customer))!.Records, Is.Empty);
        Assert.That(TaxDataLog.Entries.Select(entry => entry.Message).Distinct(), Is.EqualTo(new[]
        {
            "Refused to set the tax data of the customer C999999: unknownCustomer.",
            $"Refused to set the tax data of the customer {customer}: beforeBusinessDate.",
            $"Refused to set the tax data of the customer {customer}: taxDataNotAllowed.",
        }));
        Assert.That(await SetTaxData(customer, Day(2), Given(Aroha), request), Is.EqualTo(Set(1)), "neither the request id nor the number was used");
    }

    [Test]
    public async Task An_organisation_may_have_what_a_person_may_not()
    {
        await Start();
        var company = await CustomerWithNoTaxData(CustomerKind.Organisation);

        Assert.That(await SetTaxData(company, First, Given("35901981", 28m)), Is.EqualTo(Set(1)));
        Assert.That(await SetTaxData(company, First, Given("35901981", 17.5m)), Is.EqualTo(Refused(new TaxDataRefusal.NotAllowed("rateNotOffered"))));

        Assert.That((await TaxDataOf(company))!.Kind, Is.EqualTo(CustomerKind.Organisation));
    }

    [Test]
    public async Task Nothing_new_is_set_while_the_date_is_closing()
    {
        await Start();
        var customer = await CustomerWithNoTaxData();
        await StartTheClose(First);

        Assert.That(await SetTaxData(customer, Day(2), Given(Aroha)), Is.EqualTo(new SetTaxDataOutcome.TryAgainLater()));

        Assert.That(TaxDataLog.Entries, Is.Empty);
        var its = await TaxDataOf(customer);
        Assert.That((its?.Records.Count, its?.HoldsNow, its?.Now), Is.EqualTo(((int?)0, (TaxDataNumber?)null, TaxTreatment.At(Treatment.NoTaxNumber, TaxRate.Of(45m)))), "the read answers");
    }

    [Test]
    public async Task Of_two_at_once_for_one_customer_both_are_set_and_of_two_with_one_request_id_one_is()
    {
        await Start();
        var (customer, request) = (await CustomerWithNoTaxData(), NewTaxDataRequest());

        var two = await AtOnce(() => SetTaxData(customer, First, Given(Aroha, 17.5m), lockTimeout: Patient), () => SetTaxData(customer, First, Given(Aroha, 33m), lockTimeout: Patient));
        Assert.That(two, Is.EquivalentTo(new[] { Set(1), Set(2) }));

        var same = await AtOnce(() => SetTaxData(customer, First, Given(Aroha), request, Patient), () => SetTaxData(customer, First, Given(Aroha), request, Patient));
        Assert.That(same, Is.EquivalentTo(new[] { Set(3), AlreadySet(3) }));
        Assert.That((await TaxDataOf(customer))!.Records, Has.Count.EqualTo(3));

        // Both have read the records of the customer, and wait to write, when the test lets them go on.
        async Task<SetTaxDataOutcome[]> AtOnce(params Func<Task<SetTaxDataOutcome>>[] requests)
        {
            Task<SetTaxDataOutcome>[] asked;
            await using (var held = await HeldTable.Take(Database, "core.CustomerTaxData"))
            {
                asked = [.. requests.Select(its => its())];
                await held.UntilWaiting(asked);
            }

            return await Task.WhenAll(asked);
        }
    }

    /// <summary>What three requests at once come to: the last of them finds the number that it has read taken in its first run, and in its second.</summary>
    [Test]
    public async Task A_request_whose_number_is_taken_again_and_again_is_set_with_the_next_one()
    {
        await Start();
        var customer = await CustomerWithNoTaxData();
        var overtaken = new OvertakenClock(Clock, times: 2, () => SetTaxData(customer, First, Given(Aroha, 17.5m)));

        SetTaxDataOutcome? outcome = null;
        await Assert.ThatAsync(async () => outcome = await SetTaxData(customer, First, Given(Aroha, 33m), time: overtaken), Throws.Nothing);

        Assert.That(outcome, Is.EqualTo(Set(3)));
        Assert.That((await TaxDataOf(customer))!.Records.Select(its => its.Record.TaxData), Is.EqualTo(new[] { Given(Aroha, 17.5m), Given(Aroha, 17.5m), Given(Aroha, 33m) }));
        Assert.That(TaxDataLog.Entries, Has.Count.EqualTo(3), "each was set once");
    }

    [Test]
    public async Task Tax_data_with_nothing_given_is_set_and_is_treated_as_none()
    {
        await Start();
        var (customer, another) = (await CustomerWithNoTaxData(), await CustomerWithNoTaxData());

        Assert.That(await SetTaxData(customer, First, TaxData.Nothing), Is.EqualTo(Set(1)));

        var (nothing, none) = ((await TaxDataOf(customer))!, (await TaxDataOf(another))!);
        Assert.That((nothing.HoldsNow, nothing.Now), Is.EqualTo((TaxDataNumber.Of(1), TaxTreatment.At(Treatment.NoTaxNumber, TaxRate.Of(45m)))));
        Assert.That((none.HoldsNow, none.Now), Is.EqualTo(((TaxDataNumber?)null, nothing.Now)));
        Assert.That(await TaxDataOf(Nobody), Is.Null);
    }

    [Test]
    public async Task The_tax_data_of_many_customers_on_a_date_is_that_of_those_who_have_a_record_that_holds()
    {
        await Start();
        var (none, now, later) = (await CustomerWithNoTaxData(), await CustomerWithNoTaxData(), await CustomerWithNoTaxData());
        Assert.That(await SetTaxData(now, First, Given(Aroha, 17.5m)), Is.EqualTo(Set(1)));
        Assert.That(await SetTaxData(now, First, Given(Aroha, 33m)), Is.EqualTo(Set(2)));
        Assert.That(await SetTaxData(later, Day(3), Given("35901981")), Is.EqualTo(Set(1)));
        var reading = new HeldTaxDataReading(InterestStore.Contexts(Database.Core));

        Assert.That(await Held(First), Is.EqualTo(new[] { (now, 2) }));
        Assert.That(await Held(Day(3)), Is.EquivalentTo(new[] { (now, 2), (later, 1) }));
        Assert.That(await Held(First.AddDays(-1)), Is.Empty);
        var inATransaction = await Transactions().RecordOnce((transaction, token) => reading.Read(transaction, [now, later], First, token), CancellationToken.None);
        Assert.That(((UseCaseOutcome<IReadOnlyDictionary<CustomerNumber, CustomerTaxData>>.Done)inATransaction).Value[now].TaxData, Is.EqualTo(Given(Aroha, 33m)));
        Assert.That(() => reading.Read([], First, CancellationToken.None), Throws.ArgumentException);
        Assert.That(
            () => reading.Read([.. Enumerable.Range(1, 1001).Select(at => CustomerNumber.OfSerial(at)!)], First, CancellationToken.None), Throws.ArgumentException);

        async Task<IEnumerable<(CustomerNumber, int)>> Held(BusinessDate date) =>
            (await reading.Read([none, now, later], date, CancellationToken.None)).Select(its => (its.Key, its.Value.Number.Value)).ToList();
    }

    /// <summary>R23: setting tax data takes the business date, and no lock on an account.</summary>
    [Test]
    public async Task While_tax_data_is_being_set_an_account_of_the_customer_is_credited_and_a_close_waits()
    {
        await Start();
        var customer = await CustomerWithNoTaxData();
        var account = await Database.OpenAccount(Snzd, customer, Clock);
        Task<SetTaxDataOutcome> asked;
        Task<StartCloseOutcome> close;
        await using (var held = await HeldTable.Take(Database, "core.CustomerTaxData"))
        {
            asked = SetTaxData(customer, First, Given(Aroha), lockTimeout: Patient);
            await held.UntilWaiting(asked);

            await Credit(account, 5m);
            close = ClosingThatWaits.Start(First, CancellationToken.None);
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
        }

        Assert.That(await asked, Is.EqualTo(Set(1)));
        Assert.That(await close, Is.InstanceOf<StartCloseOutcome.Started>());
    }

    [Test]
    public async Task No_entry_holds_a_tax_number()
    {
        await Start();
        var customer = await CustomerWithNoTaxData();

        Assert.That(await SetTaxData(customer, First, Given(Aroha, 17.5m), TaxDataRequestId.Of("TD-1")), Is.EqualTo(Set(1)));
        await SetTaxData(customer, First, Given(Aroha, 28m));
        await SetTaxData(customer, First, Given(Aroha, 33m), TaxDataRequestId.Of("TD-1"));

        Assert.That(TaxDataLog.Entries, Has.Count.EqualTo(3));
        Assert.That(TaxDataLog.Entries.Select(entry => entry.Message), Has.None.Contains(Aroha));
    }

    /// <summary>R8 and R28: nothing but the rule was changed.</summary>
    [Test]
    public async Task By_another_rule_another_tax_number_is_set_and_no_rate_is_chosen()
    {
        TaxRule = new FlatTaxRule();
        await Start();
        var customer = await CustomerWithNoTaxData();

        Assert.That(await SetTaxData(customer, First, Given("T1234")), Is.EqualTo(Set(1)));
        Assert.That(await SetTaxData(customer, First, Given("T1234", 17.5m)), Is.EqualTo(Refused(new TaxDataRefusal.NotAllowed("noChoice"))));

        var its = (await TaxDataOf(customer))!;
        Assert.That((its.TaxRule, its.Now), Is.EqualTo(("flat", TaxTreatment.At(Treatment.DefaultRate, TaxRate.Of(10m)))));
    }

    private static SetTaxDataOutcome Set(int number) => new SetTaxDataOutcome.Set(TaxDataNumber.Of(number));

    private static SetTaxDataOutcome AlreadySet(int number) => new SetTaxDataOutcome.AlreadySet(TaxDataNumber.Of(number));

    private static SetTaxDataOutcome Refused(TaxDataRefusal reason) => new SetTaxDataOutcome.Refused(reason);

    /// <summary>The records of a customer, each as its number and how long it holds.</summary>
    private async Task<IEnumerable<(int, TaxDataSpan)>> Stands(CustomerNumber customer) =>
        [.. (await TaxDataOf(customer))!.Records.Select(its => (its.Record.Number.Value, its.Span))];
}
