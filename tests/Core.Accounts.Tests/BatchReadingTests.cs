using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG5 R22 and R23: what a batch took on, as the core gives it.</summary>
public sealed class BatchReadingTests : TakingOnFixture
{
    private static readonly BatchNumber One = BatchNumber.Of(1);
    private static readonly BatchNumber Two = BatchNumber.Of(2);

    [Test]
    public async Task The_customers_of_a_batch_are_given_in_pages_in_the_order_of_their_numbers()
    {
        await InFastForwardFrom(TheDate);
        await Customer(Aroha);
        await TakeCustomersOn(Two, "C000007");
        await TakeCustomersOn(One, "C000030", "C000004", "C000200", "C000011", "C000012", "C000013", "C000020", "C000021", "C000001", "C000002");

        var pages = new[] { await CustomersOf(One, null, 4), await CustomersOf(One, "C000011", 4), await CustomersOf(One, "C000021", 4) };

        Assert.That(
            pages.Select(page => page.Select(customer => customer.Number.Value)),
            Is.EqualTo(new[]
            {
                new[] { "C000001", "C000002", "C000004", "C000011" }, ["C000012", "C000013", "C000020", "C000021"], ["C000030", "C000200"],
            }));
        Assert.That(pages[0][0], Is.EqualTo(new CustomerOfABatch(CustomerNumber.Of("C000001"), Kauri.Kind, CustomerName.Of("Of C000001"))));
        Assert.That((await CustomersOf(Two, null, 1_000)).Select(customer => customer.Number.Value), Is.EqualTo(new[] { "C000007" }));
        Assert.That(await CustomersOf(BatchNumber.Of(3), null, 4), Is.Empty, "a batch that brought none");
    }

    [Test]
    public async Task The_accounts_of_a_batch_are_given_whole_in_pages_in_the_order_of_their_ids()
    {
        await ReadyToTakeOn();
        var product = await Product();
        var ofTheCore = await Account(new AccountContent(await Customer(), product));
        var freeze = new AccountFreezeToTakeOn(FreezeBlocks.Debits, StatedReason.Of("Debits blocked where it was kept"));
        HoldToTakeOn[] holds = [Hold(120m, "Card payment"), Hold(30m, "Cheque")];
        var first = Brought(product) with { Holds = holds, Freeze = freeze };
        var (second, third) = (Brought(product, 0m, Number(1)), Brought(product, 5m, Number(2)));
        await TakeOn([first, second]);
        await TakeOn([Brought(product, 7m, Number(3))], batch: 2);
        await TakeOn([third]);

        var pages = new List<IReadOnlyList<AccountOfABatch>> { await AccountsOf(One, null, 2) };
        pages.Add(await AccountsOf(One, pages[0][^1].Id, 2));

        Assert.That(pages.Select(page => page.Select(account => account.Number)), Is.EqualTo(new[] { new[] { first.Number, second.Number }, [third.Number] }));
        Assert.That(pages.SelectMany(page => page).Select(account => account.Id).ToList(), Is.EqualTo(new[] { await IdOf(first.Number), await IdOf(second.Number), await IdOf(third.Number) }));
        var read = pages[0][0];
        Assert.That(
            (read.Customer, read.Product, read.Currency, read.OpenedOn, read.TakenOn),
            Is.EqualTo((TheCustomer, product, Nzd, TheDate, new AccountTakeOn(One, AsAt, first.FirstOpenedOn, first.UnusedSince))));
        Assert.That(
            (read.Balance.Kept, read.Balance.OnHold, read.Balance.State, read.Balance.UnusedSince), Is.EqualTo((NzdOf(1250m), NzdOf(150m), AccountState.Open, first.UnusedSince)));
        Assert.That(read.Holds.Select(hold => new HoldToTakeOn(hold.Money, hold.Reason)), Is.EqualTo(holds));
        Assert.That((read.Freeze?.Blocks, read.Freeze?.Reason), Is.EqualTo(((FreezeBlocks?)freeze.Blocks, freeze.Reason)));
        Assert.That((pages[0][1].Balance.Kept, pages[0][1].Holds.Count, pages[0][1].Freeze), Is.EqualTo((NzdOf(0m), 0, (AccountFreeze?)null)));
        Assert.That((await AccountsOf(Two, null, 1_000)).Select(account => account.Number), Is.EqualTo(new[] { Number(3) }));
        Assert.That((await ReadAccount(ofTheCore))!.TakenOn, Is.Null);
        Assert.That(await AccountsOf(BatchNumber.Of(3), null, 2), Is.Empty, "a batch that brought none");
    }

    [Test]
    public async Task An_account_is_given_with_the_holds_and_the_account_freeze_that_are_in_place_now()
    {
        await ReadyToTakeOn();
        await TakeOn([Brought(await Product()) with { Holds = [Hold(120m, "Card payment"), Hold(30m, "Cheque")], Freeze = new AccountFreezeToTakeOn(FreezeBlocks.Debits, StatedReason.Of("Blocked")) }]);
        var brought = (await AccountsOf(One, null, 1)).Single();
        await Released(ReleaseHold(brought.Holds[0].Id));
        await Lifted(LiftFreeze(brought.Freeze!.Id));
        await Placed(PlaceHold(TheNumber, NzdOf(1m), reason: "Placed since"));

        var now = (await AccountsOf(One, null, 1)).Single();

        Assert.That(now.Holds.Select(hold => (hold.Money, hold.Reason.Value)), Is.EqualTo(new[] { (NzdOf(30m), "Cheque"), (NzdOf(1m), "Placed since") }));
        Assert.That((now.Balance.OnHold, now.Freeze), Is.EqualTo((NzdOf(31m), (AccountFreeze?)null)));
    }

    [TestCase(0)]
    [TestCase(1_001)]
    public async Task A_size_that_is_no_size_of_a_page_is_a_mistake_of_the_caller(int size)
    {
        await OnTheSharedDatabase();

        Assert.That(() => CustomersOf(One, null, size), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(() => AccountsOf(One, null, size), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public async Task In_a_picture_a_batch_is_as_it_was_when_the_picture_was_made()
    {
        await ReadyToTakeOn();
        var cash = await Cash();
        await TakeOn([Brought(await Product())]);

        var (before, after, customers) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await Accounts.Read(picture, One, null, 10, token);
                await Posted(Credit(TheNumber, NzdOf(1m), cash));
                await TakeCustomersOn(One, "C000006");
                return (first, await Accounts.Read(picture, One, null, 10, token), await Customers.Read(picture, One, null, 10, token));
            },
            CancellationToken.None);

        Assert.That((before[0].Balance.Kept, after[0].Balance.Kept, customers.Count), Is.EqualTo((NzdOf(1250m), NzdOf(1250m), 1)));
        Assert.That((await AccountsOf(One, null, 10))[0].Balance.Kept, Is.EqualTo(NzdOf(1251m)));
        Assert.That(await CustomersOf(One, null, 10), Has.Count.EqualTo(2));
    }

    private CustomersOfABatchReading Customers => new(Transactions());

    private AccountsOfABatchReading Accounts => new(Transactions());

    private Task<IReadOnlyList<CustomerOfABatch>> CustomersOf(BatchNumber batch, string? after, int size) =>
        Customers.Read(batch, after is null ? null : CustomerNumber.Of(after), size, CancellationToken.None);

    private Task<IReadOnlyList<AccountOfABatch>> AccountsOf(BatchNumber batch, AccountId? after, int size) => Accounts.Read(batch, after, size, CancellationToken.None);

    private static AccountNumber Number(int place) => TakingOnFixtures.NumberKeptElsewhere(100 + place);

    private static HoldToTakeOn Hold(decimal amount, string reason) => new(NzdOf(amount), StatedReason.Of(reason));

    /// <summary>Takes customers on under a batch, each an organisation that is named after its number.</summary>
    private async Task TakeCustomersOn(BatchNumber batch, params string[] numbers)
    {
        var takingOn = new CustomersTakingOn(Transactions(), Taking, Clock, NullLogger<CustomersTakingOn>.Instance);
        var page = numbers.Select(number => new CustomerToTakeOn(CustomerNumber.Of(number), new CustomerContent(Kauri.Kind, CustomerName.Of($"Of {number}")))).ToList();
        var outcome = await takingOn.TakeOn(batch, page, AskedBy.Of("load"), CancellationToken.None);
        Assert.That((outcome as TakeCustomersOnOutcome.Answered)?.Answers, Has.Count.EqualTo(numbers.Length).And.All.InstanceOf<CustomerTakingOnAnswer.TakenOn>());
    }
}
