using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R8 to R10 and R23: opening a GL account, and reading the chart.</summary>
public sealed class GlAccountTests : LedgerFixture
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly GlAccountContent Cash = new(GlAccountName.Of("Cash"), GlAccountType.Asset, Nzd, HasSubledger: false);

    [Test]
    public async Task A_GL_account_is_opened_once_with_the_business_date_the_name_and_the_time()
    {
        await OnTheSharedDatabase();
        var number = LedgerFixtures.GlAccountNumber();

        Assert.That(await Open(number, Cash), Is.EqualTo(new OpenGlAccountOutcome.Opened()));

        var opened = new GlAccount(number, Cash, Today, "local", Afternoon);
        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Open(number, Cash), Is.EqualTo(new OpenGlAccountOutcome.AlreadyOpen()));
        Assert.That(await Open(number, Cash, "another"), Is.EqualTo(new OpenGlAccountOutcome.AlreadyOpen()));
        Assert.That(await Read(number), Is.EqualTo(opened));
        Assert.That((await Mine(number)).Single(), Is.EqualTo(opened));
        Assert.That(OpeningLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Opened the GL account {number}, asset, in NZD, which local asked for."),
        }));
    }

    [Test]
    public async Task A_number_that_the_chart_has_with_anything_else_is_open_otherwise_and_nothing_changes()
    {
        await OnTheSharedDatabase();
        var number = LedgerFixtures.GlAccountNumber();
        var liability = new GlAccountContent(GlAccountName.Of("Deposits"), GlAccountType.Liability, Nzd, HasSubledger: false);
        await Open(number, liability);

        foreach (var other in new[]
        {
            liability with { Name = GlAccountName.Of("deposits") },
            liability with { Type = GlAccountType.Equity },
            liability with { Currency = Usd },
            liability with { HasSubledger = true },
        })
        {
            Assert.That(await Open(number, other), Is.EqualTo(new OpenGlAccountOutcome.OpenOtherwise(liability)), $"{other}");
        }

        Assert.That(await Read(number), Is.EqualTo(new GlAccount(number, liability, Today, "local", Afternoon)));
    }

    /// <summary>What the chart holds is told first, also when what is asked for could not be opened at all.</summary>
    [Test]
    public async Task A_number_that_the_chart_has_is_open_otherwise_before_anything_else_is_wrong()
    {
        await OnTheSharedDatabase();
        var number = LedgerFixtures.GlAccountNumber();
        await Open(number, Cash);

        Assert.That(await Open(number, Cash with { HasSubledger = true }), Is.EqualTo(new OpenGlAccountOutcome.OpenOtherwise(Cash)));
    }

    [Test]
    public async Task Only_a_liability_is_opened_with_a_subledger()
    {
        await OnTheSharedDatabase();

        foreach (var type in Enum.GetValues<GlAccountType>())
        {
            var number = LedgerFixtures.GlAccountNumber();
            var asked = new GlAccountContent(GlAccountName.Of("A name"), type, Nzd, HasSubledger: true);
            var isLiability = type == GlAccountType.Liability;

            Assert.That(
                await Open(number, asked),
                Is.EqualTo(isLiability ? new OpenGlAccountOutcome.Opened() : (OpenGlAccountOutcome)new OpenGlAccountOutcome.NoSubledgerForType()),
                $"{type}");
            Assert.That((await Read(number))?.Content, Is.EqualTo(isLiability ? asked : null), $"{type}");
        }
    }

    [Test]
    public async Task A_GL_account_is_opened_only_in_a_ledger_currency()
    {
        await InFastForward("NZD");
        var (number, inUsd) = (LedgerFixtures.GlAccountNumber(), Cash with { Currency = Usd });

        Assert.That(await Open(number, inUsd), Is.EqualTo(new OpenGlAccountOutcome.NotALedgerCurrency()));
        Assert.That(await Open(number, inUsd with { HasSubledger = true }), Is.EqualTo(new OpenGlAccountOutcome.NotALedgerCurrency()), "the currency is looked at before the subledger");
        Assert.That(await Read(number), Is.Null);

        await Keeping().Keep(Usd, AskedBy.Of("local"), CancellationToken.None);
        Assert.That(await Open(number, inUsd), Is.EqualTo(new OpenGlAccountOutcome.Opened()));
    }

    [Test]
    public async Task Of_two_at_once_with_one_content_one_opens_it_and_the_other_is_told_that_it_is_open()
    {
        await OnTheSharedDatabase();
        var number = LedgerFixtures.GlAccountNumber();
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Open(number, Cash, time: meeting), () => Open(number, Cash, "another", meeting));

        Assert.That(outcomes, Is.EquivalentTo(new OpenGlAccountOutcome[] { new OpenGlAccountOutcome.Opened(), new OpenGlAccountOutcome.AlreadyOpen() }));
        Assert.That(await Mine(number), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_two_at_once_with_two_contents_one_opens_it_and_the_other_is_told_what_won()
    {
        await OnTheSharedDatabase();
        var number = LedgerFixtures.GlAccountNumber();
        var other = Cash with { Name = GlAccountName.Of("Notes and coins") };
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(() => Open(number, Cash, time: meeting), () => Open(number, other, time: meeting));

        var won = (await Read(number))!.Content;
        Assert.That(outcomes, Is.EquivalentTo(new OpenGlAccountOutcome[] { new OpenGlAccountOutcome.Opened(), new OpenGlAccountOutcome.OpenOtherwise(won) }));
        Assert.That(outcomes[won == Cash ? 0 : 1], Is.EqualTo(new OpenGlAccountOutcome.Opened()));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_opened()
    {
        await InFastForward("NZD");
        await Closing().Start(First, CancellationToken.None);
        var number = LedgerFixtures.GlAccountNumber();

        Assert.That(await Open(number, Cash), Is.EqualTo(new OpenGlAccountOutcome.TryAgainLater()));

        Assert.That(await Read(number), Is.Null);
        Assert.That(OpeningLog.Entries, Is.Empty);
    }

    [Test]
    public async Task The_chart_gives_the_GL_accounts_in_the_order_of_their_numbers()
    {
        await OnTheSharedDatabase();
        var start = LedgerFixtures.GlAccountNumber().Value[..12];
        // In the binary collation the hyphen comes before the digits, and the digits before the letters.
        GlAccountNumber[] ordered = [GlAccountNumber.Of($"{start}-B"), GlAccountNumber.Of($"{start}10"), GlAccountNumber.Of($"{start}9"), GlAccountNumber.Of($"{start}A")];
        foreach (var number in ordered.Reverse())
        {
            await Open(number, Cash);
        }

        Assert.That((await Mine(ordered)).Select(account => account.Number), Is.EqualTo(ordered));
    }

    [Test]
    public async Task The_chart_tells_no_id_and_knows_no_GL_account_that_nobody_opened()
    {
        await OnTheSharedDatabase();

        Assert.That(await Read(LedgerFixtures.GlAccountNumber()), Is.Null);
        Assert.That(typeof(GlAccount).GetProperties().Select(property => property.Name), Is.EquivalentTo(new[] { "Number", "Content", "OpenedOn", "OpenedBy", "OpenedAt" }));
    }

    private Task<OpenGlAccountOutcome> Open(GlAccountNumber number, GlAccountContent content, string askedBy = "local", TimeProvider? time = null) =>
        Opening(time).Open(number, content, AskedBy.Of(askedBy), CancellationToken.None);

    private Task<GlAccount?> Read(GlAccountNumber number) => Chart.Read(number, CancellationToken.None);

    /// <summary>The GL accounts of the test, as the read of the whole chart gives them.</summary>
    private async Task<IReadOnlyList<GlAccount>> Mine(params GlAccountNumber[] numbers) =>
        [.. (await Chart.Read(CancellationToken.None)).GlAccounts.Where(account => numbers.Contains(account.Number))];
}
