using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>MG3 R18, R29 and R30: the date since which an account that was taken on is unused, what the bank does by it, and the read of such an account.</summary>
public sealed class UnusedSinceTakenOnTests : TakingOnFixture
{
    /// <summary>The day that the account brings, which lies more than 365 days back.</summary>
    private static readonly BusinessDate LongAgo = BusinessDate.Of(2025, 9, 9);

    [Test]
    public async Task The_account_is_unused_since_the_day_that_it_brought_and_its_take_on_record_is_read_with_it()
    {
        await ReadyToTakeOn();
        await TakenOn(Brought(await Product(dormancyPeriod: 365)) with { UnusedSince = LongAgo });

        var read = (await Reading.Read(TheNumber, CancellationToken.None))!;

        Assert.That((read.Account.OpenedOn, read.Account.Balance.UnusedSince, read.DormancyDate), Is.EqualTo((TheDate, LongAgo, BusinessDate.Of(2026, 9, 9))));
        Assert.That(read.Account.TakenOn, Is.EqualTo(new AccountTakeOn(TakingOnFixtures.Batch, AsAt, BusinessDate.Of(2025, 3, 22), LongAgo)));
        await TheComparisonAgrees();
    }

    [Test]
    public async Task An_account_that_the_core_opened_is_read_with_no_take_on_record()
    {
        await ReadyToTakeOn();

        Assert.That((await ReadAccount(await NewAccount()))!.TakenOn, Is.Null);
        await TheComparisonAgrees();
    }

    [Test]
    public async Task A_use_and_a_change_to_open_move_the_date_and_leave_the_record()
    {
        await ReadyToTakeOn();
        var (product, cash) = (await Product(), await Cash());
        await TakenOn(Brought(product) with { UnusedSince = LongAgo });

        await OnDate(TheDate.AddDays(1));
        await Posted(Credit(TheNumber, NzdOf(10m), cash));
        Assert.That(await UnusedSince(), Is.EqualTo(TheDate.AddDays(1)));
        await TheComparisonAgrees();

        await OnDate(TheDate.AddDays(2));
        await Changed(AccountState.Open, AccountState.Dormant, ChangeState(TheNumber, AccountState.Dormant));
        await Changed(AccountState.Dormant, AccountState.Open, ChangeState(TheNumber, AccountState.Open));
        Assert.That(await UnusedSince(), Is.EqualTo(TheDate.AddDays(2)));
        await TheComparisonAgrees();
        Assert.That((await ReadAccount(TheNumber))?.TakenOn?.UnusedSince, Is.EqualTo(LongAgo));
    }

    [Test]
    public async Task What_is_no_use_leaves_the_day_that_the_account_brought()
    {
        await ReadyToTakeOn();
        await TakenOn(Brought(await Product()) with { UnusedSince = LongAgo });

        await Placed(PlaceHold(TheNumber, NzdOf(10m)));
        await OfTheBanksOwn(PostingKind.Interest, TheNumber);

        Assert.That(await UnusedSince(), Is.EqualTo(LongAgo));
        await TheComparisonAgrees();
    }

    [Test]
    public async Task A_reversal_of_a_use_leaves_the_date_of_the_use()
    {
        await ReadyToTakeOn();
        await TakenOn(Brought(await Product()) with { UnusedSince = LongAgo });
        var credit = await Posted(Credit(TheNumber, NzdOf(10m), await Cash()));
        await OnDate(TheDate.AddDays(1));

        await Posted(Reverse(credit.Id));

        Assert.That(await UnusedSince(), Is.EqualTo(TheDate));
        await TheComparisonAgrees();
    }

    [Test]
    public async Task An_account_whose_day_lies_a_dormancy_period_back_is_made_dormant_by_the_close_of_the_date_on_which_it_was_taken_on()
    {
        await ReadyToTakeOn();
        var product = await Product(dormancyPeriod: 365);
        var (notDue, days) = (TakingOnFixtures.NumberKeptElsewhere(200), TheDate.ToDateOnly().DayNumber - LongAgo.ToDateOnly().DayNumber);
        await TakenOn(Brought(product) with { UnusedSince = LongAgo });
        await TakenOn(Brought(product, number: notDue) with { UnusedSince = TheDate.AddDays(-364) });
        Assert.That(days, Is.GreaterThan(365));

        await CloseUpTo(TheDate);

        Assert.That(await StatesOf([TheNumber, notDue]), Is.EqualTo(new[] { AccountState.Dormant, AccountState.Open }));
        var change = (await Changes(TheNumber)).Single();
        Assert.That((change.ChangedOn, change.ChangedBy, change.Reason), Is.EqualTo((TheDate, "eod", "Unused since 2025-09-09, for 365 business dates.")));
        Assert.That(await UnusedSince(), Is.EqualTo(LongAgo), "EOD moves no date");
        await TheComparisonAgrees();
    }

    [Test]
    public async Task A_balance_row_with_the_opening_date_in_the_place_of_the_day_differs()
    {
        await ReadyToTakeOn();
        var account = await TakenOn(Brought(await Product()) with { UnusedSince = LongAgo });
        WroteWrongRows = true;
        await Scalar(Database.Owner, $"UPDATE core.AccountBalance SET UnusedSince = '{TheDate}' WHERE AccountId = {account}");

        var comparison = await Comparing.Compare(CancellationToken.None);

        Assert.That(comparison.Agrees, Is.False);
        var its = comparison.Accounts.Single();
        Assert.That(its.Differences, Is.EqualTo(new[] { AccountDifference.UnusedSince }));
        Assert.That((its.Number, its.Figures!.UnusedSince, its.Figures.RecordsUnusedSince), Is.EqualTo((TheNumber, TheDate, LongAgo)));
        using var meter = new ProofRunMeter();
        var run = await new BooksProving(Transactions(), new TrialBalanceReading(Transactions()), Comparing, Taking, Clock, meter.Factory, NullLogger<BooksProving>.Instance)
            .Prove(NewRequest(), AskedBy.Of("local"), CancellationToken.None);
        Assert.That((run as ProveBooksOutcome.Recorded)?.Run.Found.Books, Is.EqualTo(ProvedBooks.Differ));
    }

    [Test]
    public async Task The_route_that_reads_an_account_gives_what_it_was_taken_on_with()
    {
        await ReadyToTakeOn();
        await TakenOn(Brought(await Product(dormancyPeriod: 365)) with { UnusedSince = LongAgo });
        var opened = await NewAccount();
        await using var program = await OperatorRouteProgram.Start(Database.Core, Clock);

        using var takenOn = JsonDocument.Parse((await program.Get($"/operator/core/accounts/{TheNumber}")).Body);
        var root = takenOn.RootElement;
        Assert.That(
            new[] { "openedDate", "unusedSinceDate", "dormancyDate" }.Select(name => root.GetProperty(name).GetString()), Is.EqualTo(new[] { "2026-12-06", "2025-09-09", "2026-09-09" }));
        Assert.That(root.TryGetProperty("takenOn", out var record), Is.True);
        Assert.That(record.GetRawText(), Is.EqualTo("""{"batchNumber":1,"asAtDate":"2026-12-05","firstOpenedDate":"2025-03-22","unusedSinceDate":"2025-09-09"}"""));
        Assert.That((await program.Get($"/operator/core/accounts/{opened}")).Body, Does.StartWith("""{"outcome":"found",""").And.Not.Contain("takenOn"));
    }

    private AccountWithDormancyDateReading Reading => new(new AccountReading(AccountsStore.Contexts(Database.Core)), new ProductReading(ProductsStore.Contexts(Database.Core)));

    private SubledgerComparing Comparing => new(Transactions(), new TrialBalanceReading(Transactions()), new AccountTotalsReading());

    private async Task<BusinessDate> UnusedSince() => (await BalanceRow(TheNumber))!.UnusedSince;

    private async Task TheComparisonAgrees()
    {
        var comparison = await Comparing.Compare(CancellationToken.None);
        Assert.That((comparison.Agrees, comparison.DifferingAccounts), Is.EqualTo((true, 0)));
    }
}
