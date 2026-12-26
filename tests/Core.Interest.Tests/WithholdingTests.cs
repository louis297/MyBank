using MyBank.Core.Accounts.Domain;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using Microsoft.EntityFrameworkCore;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R15, R16, R18, R23 and R24: the tax that is withheld from the interest payments of a business date.</summary>
public sealed class WithholdingTests : InterestFixture
{
    /// <summary>2026-11-30, the last day of a month.</summary>
    private static readonly BusinessDate Eve = Day(30);

    /// <summary>2026-12-01, the first day on which interest is due.</summary>
    private static readonly BusinessDate Due = Day(31);

    /// <summary>The table "One interest payment and four customers, by hand" of the spec.</summary>
    [Test]
    public async Task Four_customers_are_taxed_each_by_its_own_tax_data()
    {
        await Start();
        var chosen = await AccountOf(await CustomerWith(Given("49091850", 17.5m)), 1940.71m);
        var none = await AccountOf(await CustomerWithNoTaxData(), 1940.71m);
        var exempt = await AccountOf(await CustomerWith(Given("35901981", exempt: true), CustomerKind.Organisation), 1940.71m);
        var byDefault = await AccountOf(await CustomerWith(Given("49098576")), 1940.71m);

        await CloseUpTo(Due.AddDays(1));

        foreach (var (account, withheld, kept, accrued) in new[]
        {
            (chosen, ((int?)1, "chosenRate", (decimal?)17.5m, 1.02m), 1945.51m, "0.19455100"),
            (none, (null, "noTaxNumber", 45m, 2.62m), 1943.91m, "0.19439100"),
            (exempt, (1, "exempt", null, 0m), 1946.53m, "0.19465300"),
            (byDefault, (1, "defaultRate", 33m, 1.92m), 1944.61m, "0.19446100"),
        })
        {
            Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "5.82213000", 5.82m) }));
            Assert.That(await WithheldFrom(account), Is.EqualTo(new[] { withheld }));
            Assert.That((await Kept(account), await AccrualOf(account, Due)), Is.EqualTo((kept, accrued)));
        }

        var postings = await PostingsOf(PostingKind.Tax);
        Assert.That(postings, Has.Count.EqualTo(3), "nothing is posted for the customer who is exempt");
        foreach (var (posting, account) in postings.Zip([chosen, none, byDefault]))
        {
            var (its, id) = ((await WithholdingsOf(account)).Single(), await IdOf(account));
            Assert.That(
                (posting.Id.Value, posting.Reference.Value, posting.BookingDate, posting.ValueDate, posting.AskedBy, posting.Narrative),
                Is.EqualTo((its.PostingId, $"INT-TAX-2026-12-01-{id}", Due, Due, "eod", (Narrative?)null)));
            Assert.That(
                posting.Lines, Is.EqualTo(new[] { PostingLine.Of(Deposits, Side.Debit, its.Amount, id, LineNumber.Of(3)), PostingLine.Of(TaxPayable, Side.Credit, its.Amount) }));
            Assert.That(its.InterestPaymentId, Is.EqualTo((await PaymentsOf(account)).Single().InterestPaymentId));
        }

        Assert.That((await WithholdingsOf(exempt)).Single().PostingId, Is.Null);
        Assert.That((await BalanceOf(TaxPayable), await BalanceOf(Pair.Payable)), Is.EqualTo((5.56m, 0.76m)));
    }

    /// <summary>The table "Two corporate accounts, by hand" of the spec: two entries, the interest and then the tax.</summary>
    [Test]
    public async Task Corporate_accounts_get_their_interest_and_their_tax_as_two_entries()
    {
        var usd = Currency.FromCode("USD");
        await Start(more: usd);
        var customer = await CustomerWith(Given("10000009"), CustomerKind.Organisation, "Kauri Holdings");
        var (nzd, inUsd) = (await Corporate(Nzd, 1.825m), await Corporate(usd, 0.73m));

        await CloseUpTo(Due.AddDays(1));

        foreach (var (its, accrued, interest, tax, kept, next) in new[]
        {
            (nzd, "15.00000000", 15.00m, 4.20m, 10010.80m, "0.50054000"), (inUsd, "6.00000000", 6.00m, 1.68m, 10004.32m, "0.20008640"),
        })
        {
            Assert.That(await PaidTo(its.Account), Is.EqualTo(new[] { (Due, accrued, interest) }));
            Assert.That(await WithheldFrom(its.Account), Is.EqualTo(new[] { ((int?)1, "defaultRate", (decimal?)28m, tax) }));
            Assert.That((await Kept(its.Account), await AccrualOf(its.Account, Due)), Is.EqualTo((kept, next)));
            Assert.That(await BalanceOf(its.TaxPayable), Is.EqualTo(tax));
            Assert.That(await LinesOf(its.Account), Is.EqualTo(new[]
            {
                (PostingKind.Movement, Side.Credit, 10000m), (PostingKind.Interest, Side.Credit, interest), (PostingKind.Tax, Side.Debit, tax),
            }));
        }

        async Task<(AccountNumber Account, GlAccountNumber TaxPayable)> Corporate(Currency currency, decimal rate)
        {
            var taxPayable = await Database.OpenTaxPayable(currency, Clock);
            var product = await Database.OpenProduct(
                currency, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of([Tier.Of(Money.Zero(currency), AnnualRate.Of(rate))]), clock: Clock, taxPayable: taxPayable);
            var account = await Database.OpenAccount(product, customer, Clock);
            await Credit(account, Money.Of(10000m, currency), await Database.OpenGlAccount(GlAccountType.Asset, currency, clock: Clock));
            return (account, taxPayable);
        }
    }

    [Test]
    public async Task The_tax_is_rounded_half_away_from_zero_and_one_that_rounds_to_zero_makes_no_posting()
    {
        await Start();
        var chosen = await CustomerWith(Given("49091850", 17.5m));
        var (small, smallOfNone) = (await AccountOf(chosen, 5m), await AccountOf(await CustomerWithNoTaxData(), 5m));
        await CloseUpTo(Eve);
        var half = await AccountOf(chosen, 6000m);

        await CloseUpTo(Due.AddDays(1));

        Assert.That((await PaidTo(half), await WithheldFrom(half)), Is.EqualTo((new[] { (Due, "0.60000000", 0.60m) }, new[] { ((int?)1, "chosenRate", (decimal?)17.5m, 0.11m) })));
        Assert.That((await PaidTo(small), await WithheldFrom(small)), Is.EqualTo((new[] { (Due, "0.01500000", 0.02m) }, new[] { ((int?)1, "chosenRate", (decimal?)17.5m, 0m) })));
        Assert.That(((await WithholdingsOf(small)).Single().PostingId, await Kept(small)), Is.EqualTo(((long?)null, 5.02m)));
        Assert.That((await WithheldFrom(smallOfNone), await Kept(smallOfNone)), Is.EqualTo((new[] { ((int?)null, "noTaxNumber", (decimal?)45m, 0.01m) }, 5.01m)));
        Assert.That(await PostingsOf(PostingKind.Tax), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task No_state_no_freeze_and_no_hold_stands_in_the_way_of_the_tax()
    {
        await Start(Eve);
        var customer = await CustomerWithNoTaxData();
        var (dormant, frozen, held) = (await AccountOf(customer, 1000m), await AccountOf(customer, 1000m), await AccountOf(customer, 1000m));
        await ChangeState(dormant, AccountState.Dormant);
        await Freeze(frozen);
        await Hold(held, 1000m);

        await CloseUpTo(Due.AddDays(1));

        foreach (var account in new[] { dormant, frozen, held })
        {
            Assert.That((await WithheldFrom(account), await Kept(account)), Is.EqualTo((new[] { ((int?)null, "noTaxNumber", (decimal?)45m, 0.05m) }, 1000.05m)));
        }
    }

    [Test]
    public async Task An_account_whose_product_names_no_tax_payable_is_paid_in_full_and_one_whose_product_pays_none_is_neither_paid_nor_taxed()
    {
        await Start(Eve);
        var customer = await CustomerWithNoTaxData();
        var (ofPe2, taxed, none) = (await AccountOf(customer, 1000m, await ProductOfPe2()), await AccountOf(customer, 1000m), await AccountOf(customer, 1000m, await ProductThatPaysNone()));

        await CloseUpTo(Due.AddDays(1));

        Assert.That((await PaidTo(ofPe2), await Kept(ofPe2)), Is.EqualTo((new[] { (Due, "0.10000000", 0.10m) }, 1000.10m)));
        Assert.That((await PaymentsOf(none), await Kept(none)), Is.EqualTo((Array.Empty<InterestPaymentRecord>(), 1000m)));
        Assert.That((await WithholdingsOf(ofPe2), await WithholdingsOf(none)), Is.EqualTo((Array.Empty<WithholdingRecord>(), Array.Empty<WithholdingRecord>())));
        Assert.That((await PostingsOf(PostingKind.Tax)).Select(posting => posting.Reference.Value), Is.EqualTo(new[] { $"INT-TAX-2026-12-01-{await IdOf(taxed)}" }));
    }

    [Test]
    public async Task The_tax_data_that_holds_on_the_date_taxes_the_whole_of_what_the_month_earned()
    {
        await Start();
        var customer = await CustomerWith(Given("49091850", 17.5m));
        var account = await AccountOf(customer, 1940.71m);
        foreach (var (from, rate) in new[] { (Day(20), 33m), (Day(32), 10.5m) })
        {
            await SetTaxData(customer, from, Given("49091850", rate));
        }

        await CloseUpTo(Due.AddDays(1));

        Assert.That(await WithheldFrom(account), Is.EqualTo(new[] { ((int?)2, "chosenRate", (decimal?)33m, 1.92m) }));
    }

    /// <summary>Where the work is cut off: before a page, or inside it, and there after its bank postings or after its interest payments.</summary>
    public enum Place
    {
        Before,
        AfterThePostings,
        AfterThePayments,
    }

    [Test]
    public async Task Cut_off_at_any_place_each_account_is_taxed_once_by_the_next_run([Values(1, 2, 3)] int page, [Values] Place place)
    {
        await Start(Eve);
        var accounts = await FiveTaxedAccounts();
        await CloseUpTo(Due);
        await StartTheClose(Due);
        var first = (await IdOf(accounts[(page - 1) * 2].Account)).Value;

        if (place == Place.Before)
        {
            using var stop = new CancellationTokenSource();
            if (page == 1)
            {
                await stop.CancelAsync();
            }

            Assert.That(await Paying(2, new AfterPages<Paying>(page - 1, stop.CancelAsync)).Pay(Due, stop.Token, CancellationToken.None), Is.EqualTo(new PayOutcome.Stopped()));
        }
        else
        {
            var table = place == Place.AfterThePostings ? "InterestPayment" : "Withholding";
            await CutOff(table, $"AccountId <> {first}");
            Assert.That(() => Pay(Due, page: 2), Throws.Exception);
            await CutOffNoMore(table);
        }

        for (var at = 0; at < accounts.Count; at++)
        {
            var (account, tax) = accounts[at];
            var done = at < (page - 1) * 2;
            Assert.That(
                ((await PaymentsOf(account)).Count, (await WithholdingsOf(account)).Count, await Kept(account)), Is.EqualTo(done ? (1, 1, 1000.10m - tax) : (0, 0, 1000m)), $"the account {at + 1}");
        }

        Assert.That(await Pay(Due, page: 2), Is.EqualTo(new PayOutcome.Paid(5)));

        await EachIsTaxedOnce(accounts);
    }

    [Test]
    public async Task Two_runs_at_once_withhold_the_tax_of_each_account_once()
    {
        await Start(Eve);
        var accounts = await FiveTaxedAccounts();
        await CloseUpTo(Due);
        await StartTheClose(Due);

        var both = await Task.WhenAll(Pay(Due, page: 2), Pay(Due, page: 2));

        Assert.That(both, Is.All.EqualTo(new PayOutcome.Paid(5)));
        await EachIsTaxedOnce(accounts);
        Assert.That(
            Meter.Withheld(), Is.EquivalentTo(new Dictionary<string, long> { ["chosenRate"] = 2, ["noTaxNumber"] = 1, ["exempt"] = 1, ["defaultRate"] = 1 }), "one is counted for each, and none twice");
    }

    /// <summary>Of three accounts, the customer of the second is exempt.</summary>
    [Test]
    public async Task The_interest_of_an_account_is_posted_right_before_its_tax()
    {
        await Start(Eve);
        foreach (var taxData in new[] { TaxData.Nothing, Given("49091850", exempt: true), TaxData.Nothing })
        {
            await AccountOf(await CustomerWith(taxData), 1000m);
        }

        await CloseUpTo(Due.AddDays(1));

        await using var context = LedgerStore.Contexts(Database.Core).Create();
        var kinds = await context.Postings.AsNoTracking()
            .Where(row => row.BookingDate == Due && (row.PostingKind == PostingKind.Interest || row.PostingKind == PostingKind.Tax))
            .OrderBy(row => row.PostingId).Select(row => row.PostingKind).ToListAsync();
        Assert.That(kinds, Is.EqualTo(new[] { PostingKind.Interest, PostingKind.Tax, PostingKind.Interest, PostingKind.Interest, PostingKind.Tax }));
    }

    [Test]
    public async Task A_rule_that_takes_more_than_the_interest_is_a_fault_and_its_page_writes_nothing()
    {
        TaxRule = new RuleOfATest(NzdOf(0.11m));
        await Start(Eve);
        var account = await AccountThatHolds(1000m);
        await CloseUpTo(Due);
        await StartTheClose(Due);

        Assert.That(() => Pay(Due), Throws.InvalidOperationException);

        Assert.That((await PaymentsOf(account)).Count, Is.Zero);
        Assert.That(await Kept(account), Is.EqualTo(1000m));
        Assert.That(await PostingsOf(PostingKind.Interest), Is.Empty);
    }

    /// <summary>R8: nothing but the rule was changed.</summary>
    [Test]
    public async Task By_another_rule_another_tax_is_withheld()
    {
        TaxRule = new FlatTaxRule();
        await Start();
        var (known, unknown) = (await AccountOf(await CustomerWith(Given("T1234")), 1940.71m), await AccountOf(await CustomerWithNoTaxData(), 1940.71m));

        await CloseUpTo(Due.AddDays(1));

        Assert.That(await WithheldFrom(known), Is.EqualTo(new[] { ((int?)1, "defaultRate", (decimal?)10m, 0.58m) }));
        Assert.That(await WithheldFrom(unknown), Is.EqualTo(new[] { ((int?)null, "noTaxNumber", (decimal?)20m, 1.16m) }));
    }

    /// <summary>R18: an account that was paid on the due date, whose interest an adjustment took back and a write-off gave up.</summary>
    [Test]
    public async Task No_tax_is_worked_out_from_an_accrual_an_interest_adjustment_or_a_write_off()
    {
        await Start();
        var account = await AccountThatWasPaidTooMuch();
        Assert.That(await AdjustmentsOf(account), Is.Not.Empty);
        await WriteOff(account);
        Assert.That(await WriteOffsOf(account), Has.Count.EqualTo(1));

        Assert.That(await WithheldFrom(account), Is.EqualTo(new[] { ((int?)1, "exempt", (decimal?)null, 0m) }), "that of its one interest payment");
        Assert.That(await PostingsOf(PostingKind.Tax), Is.Empty);
    }

    [Test]
    public async Task Tax_moves_only_its_own_counter_and_adds_no_entry_to_the_log()
    {
        await Start(Eve);
        await FiveTaxedAccounts();
        await CloseUpTo(Due);
        await StartTheClose(Due);

        await Pay(Due, page: 2);

        Assert.That(Meter.Withheld(), Is.EquivalentTo(new Dictionary<string, long> { ["chosenRate"] = 2, ["noTaxNumber"] = 1, ["exempt"] = 1, ["defaultRate"] = 1 }));
        Assert.That(Meter.Of(InterestMeter.Payments).Sum(its => its.Value), Is.EqualTo(5));
        Assert.That(PayingLog.Entries, Has.Count.EqualTo(4), "three pages and the date");
    }

    /// <summary>
    /// Opens accounts that each hold 1,000.00, which is paid 0.10 for a day, of customers with different tax data. Each is given with the tax of that, rounded.
    /// </summary>
    private async Task<IReadOnlyList<(AccountNumber Account, decimal Tax)>> FiveTaxedAccounts()
    {
        var accounts = new List<(AccountNumber, decimal)>();
        foreach (var (taxData, tax) in new (TaxData?, decimal)[]
        {
            (Given("49091850", 17.5m), 0.02m), (null, 0.05m), (Given("49091850", exempt: true), 0m), (Given("49091850"), 0.03m), (Given("49091850", 10.5m), 0.01m),
        })
        {
            accounts.Add((await AccountOf(taxData is null ? await CustomerWithNoTaxData() : await CustomerWith(taxData), 1000m), tax));
        }

        return accounts;
    }

    private async Task EachIsTaxedOnce(IReadOnlyList<(AccountNumber Account, decimal Tax)> accounts)
    {
        foreach (var (account, tax) in accounts)
        {
            Assert.That(await PaidTo(account), Is.EqualTo(new[] { (Due, "0.10000000", 0.10m) }));
            Assert.That((await WithheldFrom(account)).Select(its => its.Tax), Is.EqualTo(new[] { tax }));
            Assert.That(await Kept(account), Is.EqualTo(1000.10m - tax));
        }

        Assert.That(((await PostingsOf(PostingKind.Interest)).Count, (await PostingsOf(PostingKind.Tax)).Count), Is.EqualTo((5, 4)));
        Assert.That(await BalanceOf(TaxPayable), Is.EqualTo(accounts.Sum(its => its.Tax)));
    }

    /// <summary>The lines that name an account, in their order, each as the kind of its posting, its side and its amount.</summary>
    private async Task<IReadOnlyList<(PostingKind, Side, decimal)>> LinesOf(AccountNumber account)
    {
        var id = await IdOf(account);
        var postings = (await PostingsOf(PostingKind.Movement)).Concat(await PostingsOf(PostingKind.Interest)).Concat(await PostingsOf(PostingKind.Tax));
        return
        [
            .. postings.OrderBy(posting => posting.Id.Value).SelectMany(posting => posting.Lines, (posting, line) => (posting, line))
                .Where(its => its.line.Account == id).Select(its => (its.posting.Kind, its.line.Side, its.line.Amount.Amount)),
        ];
    }
}
