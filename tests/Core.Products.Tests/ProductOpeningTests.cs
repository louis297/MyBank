using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R7, R19 and R20, PE2 R8, PE4 R4, and PE5 R4: opening a product.</summary>
public sealed class ProductOpeningTests : ProductsFixture
{
    private static readonly OpenProductOutcome Opened = new OpenProductOutcome.Opened();
    private static readonly OpenProductOutcome AlreadyOpen = new OpenProductOutcome.AlreadyOpen();
    private static readonly OpenProductOutcome TryAgainLater = new OpenProductOutcome.TryAgainLater();

    [Test]
    public async Task A_product_that_pays_interest_is_opened_with_its_first_rate_set()
    {
        await OnTheSharedDatabase();
        var (code, deposits) = (NewCode(), await Deposits());

        Assert.That(await OpenProduct(code, Savings(deposits)), Is.EqualTo(Opened));

        var row = await ProductRow(code);
        Assert.That(
            (row?.ProductCode, row?.Name, row?.Currency, row?.GlAccountNumber, row?.PaysInterest, row?.DayCount),
            Is.EqualTo((code.Value, "Savings account", Nzd, deposits.Value, true, "actual365")));
        Assert.That(((await Read(code)).Product.InterestGlAccounts, (await Read(code)).Product.TaxPayable), Is.EqualTo((Interest(), Tax())));
        Assert.That((row?.OpenedOn, row?.OpenedBy, row?.OpenedAt), Is.EqualTo((Today, "local", Afternoon)));
        var rateSet = (await RateSetRows(code)).Single();
        Assert.That(
            (rateSet.RateSetNumber, rateSet.Currency, rateSet.HoldsFrom, rateSet.SetOn, rateSet.SetBy, rateSet.SetAt, rateSet.RequestId),
            Is.EqualTo((1, Nzd, Today, Today, "local", Afternoon, (string?)null)));
        Assert.That(await TierRows(code, 1), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 3.65m) }));
    }

    [Test]
    public async Task A_product_that_pays_none_is_opened_with_no_day_count_and_no_rate_set()
    {
        await OnTheSharedDatabase();
        var code = NewCode();

        Assert.That(await OpenProduct(code, Plain(await Deposits())), Is.EqualTo(Opened));

        var row = await ProductRow(code);
        Assert.That((row?.Name, row?.PaysInterest, row?.DayCount), Is.EqualTo(("Corporate account", false, (string?)null)));
        Assert.That(((await Read(code)).Product.InterestGlAccounts, (await Read(code)).Product.TaxPayable), Is.EqualTo(((InterestGlAccounts?)null, (GlAccountNumber?)null)));
        Assert.That(await RateSetRows(code), Is.Empty);
    }

    [Test]
    public async Task The_tiers_of_the_first_rate_set_are_kept_at_their_places()
    {
        await OnTheSharedDatabase();
        var code = await Product(Savings(await Deposits(), ThreeTiers));

        Assert.That(await TierRows(code, 1), Is.EqualTo(new[] { (1, Money.Zero(Nzd), 1.825m), (2, Money.Of(10000m, Nzd), 3.65m), (3, Money.Of(50000m, Nzd), 5.475m) }));
    }

    [Test]
    public async Task Two_products_stand_under_one_GL_account_and_one_is_in_USD_under_deposits_in_USD()
    {
        await OnTheSharedDatabase();
        var (deposits, inUsd) = (await Deposits(), NewCode());

        await Product(Savings(deposits));
        await Product(Savings(deposits));
        Assert.That(await OpenProduct(inUsd, Savings(await Deposits(Usd), Rates(1.825m, Usd))), Is.EqualTo(Opened));

        Assert.That((await ProductRow(inUsd))?.Currency, Is.EqualTo(Usd));
        Assert.That(await TierRows(inUsd, 1), Is.EqualTo(new[] { (1, Money.Zero(Usd), 1.825m) }));
    }

    [Test]
    public async Task The_same_request_again_finds_the_product_open()
    {
        await OnTheSharedDatabase();
        var (code, content) = (NewCode(), Savings(await Deposits(), ThreeTiers));
        await OpenProduct(code, content);
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await OpenProduct(code, content), Is.EqualTo(AlreadyOpen));
        Assert.That(await OpenProduct(code, content, "another"), Is.EqualTo(AlreadyOpen), "who asks is not content");

        Assert.That(((await ProductRow(code))?.OpenedBy, (await ProductRow(code))?.OpenedAt), Is.EqualTo(("local", Afternoon)));
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
        Assert.That(OpeningLog.Entries, Has.Count.EqualTo(1), "a repeat logs nothing");
    }

    [Test]
    public async Task A_code_that_names_another_product_is_open_otherwise_with_what_that_one_was_opened_with()
    {
        await OnTheSharedDatabase();
        DayCounts = new DayCounts(new Actual365(), new Test360());
        var (code, deposits) = (NewCode(), await Deposits());
        var its = Savings(deposits);
        await OpenProduct(code, its);
        var another = await Database.OpenInterestGlAccounts(Nzd, Clock);

        foreach (var (other, what) in new[]
        {
            (Savings(deposits, name: "Another account"), "another name"),
            (Plain(deposits), "that pays none"),
            (Savings(deposits, dayCount: DayCountWord.Of("test360")), "another day count"),
            (Savings(deposits, Rates(3.66m)), "another rate"),
            (Savings(deposits, Tiers.Of(Tier(0m, 3.65m), Tier(100m, 4m))), "a second tier"),
            (Savings(await Deposits()), "another GL account"),
            (Savings(deposits, interest: Interest() with { Payable = another.Payable }), "another interest payable"),
            (Savings(deposits, interest: Interest() with { Expense = another.Expense }), "another interest expense"),
            (Savings(deposits, tax: another.Payable), "another tax payable"),
        })
        {
            Assert.That(await OpenProduct(code, other), Is.EqualTo(new OpenProductOutcome.OpenOtherwise(its)), what);
        }

        Assert.That((await ProductRow(code))?.Name, Is.EqualTo("Savings account"));
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
        Assert.That(OpeningLog.Entries, Has.Count.EqualTo(1));
    }

    /// <summary>PE5 R4: whether a product pays interest does not matter to its dormancy period, and the period is content.</summary>
    [Test]
    public async Task A_dormancy_period_is_kept_with_a_product_and_another_one_or_none_is_open_otherwise()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();

        foreach (var of in new Func<DormancyPeriod?, ProductContent>[] { period => Savings(deposits, period: period), period => Plain(deposits, period: period) })
        {
            var (with, without) = (NewCode(), NewCode());
            var its = of(DormancyPeriod.Of(365));
            Assert.That(await OpenProduct(with, its), Is.EqualTo(Opened));
            Assert.That(await OpenProduct(without, of(null)), Is.EqualTo(Opened));

            Assert.That((await Read(with)).Product.DormancyPeriod, Is.EqualTo(DormancyPeriod.Of(365)));
            Assert.That((await Read(without)).Product.DormancyPeriod, Is.Null);
            Assert.That(await OpenProduct(with, its), Is.EqualTo(AlreadyOpen));
            Assert.That(await OpenProduct(with, of(DormancyPeriod.Of(366))), Is.EqualTo(new OpenProductOutcome.OpenOtherwise(its)), "another period");
            Assert.That(await OpenProduct(with, of(null)), Is.EqualTo(new OpenProductOutcome.OpenOtherwise(its)), "no period, where the product sets one");
            Assert.That(await OpenProduct(without, its), Is.EqualTo(new OpenProductOutcome.OpenOtherwise(of(null))), "a period, where the product sets none");
        }
    }

    [Test]
    public async Task A_product_that_the_bank_cannot_have_is_refused_with_its_reason_and_is_opened_once_that_is_put_right()
    {
        await OnTheSharedDatabase();
        var (deposits, noSubledger) = (await Deposits(), await Database.OpenGlAccount(GlAccountType.Liability, Nzd, clock: Clock));
        var (code, cash) = (NewCode(), await Database.OpenGlAccount(GlAccountType.Asset, Nzd, clock: Clock));
        var unknown = LedgerFixtures.GlAccountNumber();
        var unknownDayCount = DayCountWord.Of("actual360");

        foreach (var (content, reason, word) in new (ProductContent, ProductRefusal, string)[]
        {
            (Savings(deposits, dayCount: unknownDayCount), new ProductRefusal.UnknownDayCount(), "unknownDayCount"),
            (Savings(unknown), new ProductRefusal.UnknownGlAccount(), "unknownGlAccount"),
            (Plain(cash), new ProductRefusal.NoSubledger(), "noSubledger"),
            (Savings(noSubledger), new ProductRefusal.NoSubledger(), "noSubledger"),
            (Savings(deposits, Rates(3.65m, Usd)), new ProductRefusal.WrongCurrency(Nzd), "wrongCurrency"),
            (Savings(unknown, dayCount: unknownDayCount), new ProductRefusal.UnknownDayCount(), "unknownDayCount"),
        })
        {
            var before = OpeningLog.Entries.Count;

            Assert.That(await OpenProduct(code, content), Is.EqualTo(new OpenProductOutcome.Refused(reason)), $"{content}");

            Assert.That(await ProductRow(code), Is.Null);
            Assert.That(OpeningLog.Entries.Skip(before).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Information, $"Refused to open the product {code}: {word}."),
            }));
        }

        Assert.That(await OpenProduct(code, Savings(deposits)), Is.EqualTo(Opened));
    }

    /// <summary>PE2 R8: the GL accounts of interest are looked at after everything else, the interest expense first.</summary>
    [Test]
    public async Task GL_accounts_that_the_interest_of_a_product_cannot_be_booked_to_are_refused_with_what_was_found()
    {
        await OnTheSharedDatabase();
        var (code, deposits, asset, unknown) = (NewCode(), await Deposits(), await Database.OpenGlAccount(GlAccountType.Asset, Nzd, clock: Clock), LedgerFixtures.GlAccountNumber());
        var (good, inUsd) = (Interest(), Interest(Usd));
        var underTheExpense = await Database.OpenGlAccount(GlAccountType.Liability, Usd, hasSubledger: true, clock: Clock);

        foreach (var (interest, wrong, found) in new[]
        {
            (good with { Expense = unknown }, unknown, InterestGlAccountFault.Unknown),
            (good with { Payable = unknown }, unknown, InterestGlAccountFault.Unknown),
            (good with { Expense = inUsd.Expense }, inUsd.Expense, InterestGlAccountFault.WrongCurrency),
            (good with { Payable = inUsd.Payable }, inUsd.Payable, InterestGlAccountFault.WrongCurrency),
            (good with { Payable = underTheExpense }, underTheExpense, InterestGlAccountFault.WrongCurrency),
            (good with { Payable = deposits }, deposits, InterestGlAccountFault.HasSubledger),
            (good with { Expense = deposits }, deposits, InterestGlAccountFault.HasSubledger),
            (good with { Expense = asset }, asset, InterestGlAccountFault.WrongType),
            (good with { Payable = good.Expense }, good.Expense, InterestGlAccountFault.WrongType),
            (good with { Expense = good.Payable }, good.Payable, InterestGlAccountFault.WrongType),
            (new InterestGlAccounts(asset, unknown), asset, InterestGlAccountFault.WrongType),
        })
        {
            Assert.That(
                await OpenProduct(code, Savings(deposits, interest: interest)),
                Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.InterestGlAccount(wrong, found))),
                $"{interest}");
            Assert.That(await ProductRow(code), Is.Null);
            Assert.That(OpeningLog.Entries[^1].Message, Is.EqualTo($"Refused to open the product {code}: interestGlAccount."));
        }

        Assert.That(
            await OpenProduct(code, Savings(await Deposits(Usd), interest: good with { Expense = unknown })), Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.WrongCurrency(Usd))));
        Assert.That(await OpenProduct(code, Savings(deposits)), Is.EqualTo(Opened));
    }

    /// <summary>PE4 R4: the tax payable is looked at last, after the GL accounts of interest.</summary>
    [Test]
    public async Task A_GL_account_that_the_tax_of_a_product_cannot_be_booked_to_is_refused_with_what_was_found()
    {
        await OnTheSharedDatabase();
        var (code, deposits, unknown) = (NewCode(), await Deposits(), LedgerFixtures.GlAccountNumber());
        var (asset, expense) = (await Database.OpenGlAccount(GlAccountType.Asset, Nzd, clock: Clock), await Database.OpenGlAccount(GlAccountType.Expense, Nzd, clock: Clock));

        foreach (var (tax, found) in new[]
        {
            (unknown, InterestGlAccountFault.Unknown),
            (Tax(Usd), InterestGlAccountFault.WrongCurrency),
            (deposits, InterestGlAccountFault.HasSubledger),
            (asset, InterestGlAccountFault.WrongType),
            (expense, InterestGlAccountFault.WrongType),
        })
        {
            Assert.That(await OpenProduct(code, Savings(deposits, tax: tax)), Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.TaxGlAccount(tax, found))), $"{found}");
            Assert.That(await ProductRow(code), Is.Null);
            Assert.That(OpeningLog.Entries[^1].Message, Is.EqualTo($"Refused to open the product {code}: taxGlAccount."));
        }

        Assert.That(
            await OpenProduct(code, Savings(deposits, interest: Interest() with { Payable = asset }, tax: unknown)),
            Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.InterestGlAccount(asset, InterestGlAccountFault.WrongType))));
        Assert.That(await OpenProduct(code, Savings(deposits)), Is.EqualTo(Opened));
    }

    /// <summary>PE1 R7: what is owed to customers and what is owed to the tax office are never one figure.</summary>
    [Test]
    public async Task A_GL_account_that_another_product_names_in_the_other_role_is_refused()
    {
        await OnTheSharedDatabase();
        var (code, deposits, another) = (NewCode(), await Deposits(), await Database.OpenInterestGlAccounts(Nzd, Clock));
        await Product(Savings(deposits));

        Assert.That(
            await OpenProduct(code, Savings(deposits, interest: Interest() with { Payable = Tax() }, tax: another.Payable)),
            Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.InterestGlAccount(Tax(), InterestGlAccountFault.OtherRole))));
        Assert.That(
            await OpenProduct(code, Savings(deposits, interest: another, tax: Interest().Payable)),
            Is.EqualTo(new OpenProductOutcome.Refused(new ProductRefusal.TaxGlAccount(Interest().Payable, InterestGlAccountFault.OtherRole))));

        Assert.That(await ProductRow(code), Is.Null);
        Assert.That(InterestGlAccountFault.OtherRole.Word(), Is.EqualTo("otherRole"));
        Assert.That(await OpenProduct(code, Savings(deposits)), Is.EqualTo(Opened), "the same roles again");
    }

    [Test]
    public async Task Of_two_at_once_that_give_two_GL_accounts_opposite_roles_one_is_opened()
    {
        await InFastForward();
        var (codes, deposits) = (new[] { NewCode(), NewCode() }, await Deposits());
        var contents = new[] { Savings(deposits), Savings(deposits, interest: Interest() with { Payable = Tax() }, tax: Interest().Payable) };
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(
            () => OpenProduct(codes[0], contents[0], lockTimeout: Patient, time: meeting), () => OpenProduct(codes[1], contents[1], lockTimeout: Patient, time: meeting));

        Assert.That(outcomes, Has.One.EqualTo(Opened).And.One.InstanceOf<OpenProductOutcome.Refused>());
        var refused = (ProductRefusal.InterestGlAccount)outcomes.OfType<OpenProductOutcome.Refused>().Single().Reason;
        Assert.That(refused.Found, Is.EqualTo(InterestGlAccountFault.OtherRole));
        Assert.That(await ProductRow(codes[Array.IndexOf(outcomes, Opened)]), Is.Not.Null);
        Assert.That(await ProductRow(codes[1 - Array.IndexOf(outcomes, Opened)]), Is.Null);
    }

    [Test]
    public async Task An_opening_is_logged_once_with_what_it_opened()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var (savings, plain) = (await Product(Savings(deposits)), await Product(Plain(deposits)));

        Assert.That(OpeningLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Opened the product {savings} in NZD, under the GL account {deposits}, pays interest: True, which local asked for."),
            (LogLevel.Information, $"Opened the product {plain} in NZD, under the GL account {deposits}, pays interest: False, which local asked for."),
        }));
    }

    [Test]
    public async Task Of_two_at_once_for_one_code_one_opens_the_product_and_the_other_finds_it()
    {
        await InFastForward();
        var (code, content) = (NewCode(), Savings(await Deposits()));
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(
            () => OpenProduct(code, content, lockTimeout: Patient, time: meeting), () => OpenProduct(code, content, "another", Patient, meeting));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened, AlreadyOpen }));
        Assert.That(await ProductRow(code), Is.Not.Null);
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
        Assert.That(OpeningLog.Entries, Has.Count.EqualTo(1), "the one that was run once more logged nothing");
    }

    [Test]
    public async Task Of_two_at_once_for_one_code_with_two_names_one_is_told_what_the_other_opened()
    {
        await InFastForward();
        var (code, deposits) = (NewCode(), await Deposits());
        var contents = new[] { Savings(deposits, name: "One"), Savings(deposits, name: "Other") };
        using var meeting = new MeetingClock(Clock);

        var outcomes = await MeetingClock.Both(
            () => OpenProduct(code, contents[0], lockTimeout: Patient, time: meeting), () => OpenProduct(code, contents[1], lockTimeout: Patient, time: meeting));

        var opened = contents[Array.IndexOf(outcomes, Opened)];
        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened, new OpenProductOutcome.OpenOtherwise(opened) }));
        Assert.That((await ProductRow(code))?.Name, Is.EqualTo(opened.Name.Value));
    }

    [Test]
    public async Task An_opening_that_lost_a_lock_once_is_run_once_more_and_opens_and_logs_once()
    {
        await InFastForward();
        var (code, content) = (NewCode(), Savings(await Deposits()));
        await using var held = await HeldForOneRun.Take(Database, "core.RateTier", Clock);

        Assert.That(await OpenProduct(code, content, lockTimeout: Brief, time: held), Is.EqualTo(Opened));

        Assert.That(held.Reads, Is.EqualTo(2), "the first run lost the lock, and the second did not");
        Assert.That(await ProductRow(code), Is.Not.Null);
        Assert.That(await RateSetRows(code), Has.Count.EqualTo(1));
        Assert.That(OpeningLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_opened_and_a_repeat_is_not_answered()
    {
        await InFastForward();
        var content = Savings(await Deposits());
        var (before, during) = (await Product(content), NewCode());
        await StartAlone();

        Assert.That(await OpenProduct(during, content), Is.EqualTo(TryAgainLater));
        Assert.That(await OpenProduct(before, content), Is.EqualTo(TryAgainLater));

        Assert.That(await ProductRow(during), Is.Null);
    }

    [Test]
    public async Task A_core_with_no_business_date_opens_no_product()
    {
        await Empty();
        var code = NewCode();

        Assert.That(await OpenProduct(code, Savings(GlAccountNumber.Of("2010-NZD"))), Is.EqualTo(TryAgainLater));

        Assert.That(await ProductRow(code), Is.Null);
        Assert.That(OpeningLog.Entries, Is.Empty);
    }
}
