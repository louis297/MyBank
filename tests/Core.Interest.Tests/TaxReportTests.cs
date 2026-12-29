using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R21 and R22: the tax report, and its lines.</summary>
public sealed class TaxReportTests : InterestFixture
{
    private const string Aroha = "49091850";
    private const string Company = "35901981";
    private const string Hana = "49098576";
    private const string Wiremu = "136410132";

    private static readonly Currency Usd = Currency.FromCode("USD");

    /// <summary>The table "One interest payment and four customers, by hand" of the spec, and the example of the report under "Routes and wire shapes".</summary>
    [Test]
    public async Task The_report_of_a_month_has_the_sums_of_its_interest_payments_and_agrees_with_the_GL()
    {
        await Start();
        await FourCustomers();
        await CloseUpTo(Day(32));

        var report = await ReportOf("2026-12");

        Assert.That((report.Currency, report.Period.First, report.Period.Last, report.PeriodClosed), Is.EqualTo((Nzd, Day(31), Day(61), false)));
        Assert.That(Sums(report), Is.EqualTo((17.46m, 5.56m, 5.82m)));
        Assert.That((report.InterestPayments, report.Lines), Is.EqualTo((4, 4)));
        Assert.That(report.GlAccounts, Is.EqualTo(new[] { new TaxOfAGlAccount(TaxPayable, NzdOf(5.56m), NzdOf(0m)) }));
        Assert.That((report.TaxInGl, report.Difference, report.Agrees), Is.EqualTo((NzdOf(5.56m), NzdOf(0m), true)));

        var before = await ReportOf("2026-11");
        Assert.That((before.PeriodClosed, Sums(before), before.InterestPayments, before.Lines), Is.EqualTo((true, (0m, 0m, 0m), 0, 0)));
        Assert.That(before.GlAccounts, Is.EqualTo(new[] { new TaxOfAGlAccount(TaxPayable, NzdOf(0m), NzdOf(0m)) }));
        Assert.That(before.Agrees, Is.True);
    }

    /// <summary>The account is paid 5.82 on 2026-12-01 and taxed 1.02, then holds 1,945.51, and is paid 31 days of 0.194551 on 2027-01-01.</summary>
    [Test]
    public async Task A_run_of_months_has_the_sums_of_all_of_them_and_each_month_its_own()
    {
        await Start();
        var account = await AccountOf(await CustomerWith(Given(Aroha, 17.5m)), 1940.71m);
        await CloseUpTo(Day(63));

        Assert.That(await PaymentsOf(account), Has.Count.EqualTo(2));
        Assert.That(((await ReportOf("2026-12")).PeriodClosed, (await ReportOf("2027-01")).PeriodClosed), Is.EqualTo((true, false)));
        Assert.That(Sums(await ReportOf("2026-12")), Is.EqualTo((5.82m, 1.02m, 0m)));
        Assert.That(Sums(await ReportOf("2027-01")), Is.EqualTo((6.03m, 1.06m, 0m)));
        var both = await ReportOf("2026-12", "2027-01");
        Assert.That((Sums(both), both.InterestPayments, both.Lines, both.Agrees), Is.EqualTo(((11.85m, 2.08m, 0m), 2, 1, true)));
        Assert.That(both.GlAccounts.Single().Credits, Is.EqualTo(NzdOf(2.08m)));
    }

    /// <summary>The second customer of the table: 2.62 of 5.82 on 2026-12-01, and 0.02 of 0.19 off the cycle on the day after.</summary>
    [Test]
    public async Task A_period_that_has_not_closed_has_what_was_paid_in_it_so_far_and_the_line_is_that_of_the_last_payment()
    {
        await Start();
        var customer = await CustomerWithNoTaxData(name: "Wiremu Parata");
        var account = await AccountOf(customer, 1940.71m);
        await CloseUpTo(Day(32));
        await SetTaxData(customer, Day(32), Given(Wiremu, 10.5m));
        await PayOffCycle(account);

        var report = await ReportOf("2026-12");

        Assert.That((report.PeriodClosed, Sums(report), report.InterestPayments, report.Lines, report.Agrees), Is.EqualTo((false, (6.01m, 2.64m, 0m), 2, 1, true)));
        Assert.That((await LinesOf("2026-12")).Lines, Is.EqualTo(new[]
        {
            new TaxReportLine(
                account, new CustomerOfAList(customer, CustomerKind.Person, CustomerName.Of("Wiremu Parata")), TaxNumber.Of(Wiremu), NzdOf(6.01m), NzdOf(2.64m), NzdOf(0m), 2, Day(32),
                Treatment.ChosenRate, TaxRate.Of(10.5m)),
        }));
    }

    [Test]
    public async Task The_lines_have_each_account_with_its_customer_and_add_up_to_the_report()
    {
        await Start();
        var accounts = await FourCustomers();
        await CloseUpTo(Day(32));

        var page = await LinesOf("2026-12");

        Assert.That(page.More, Is.False);
        Assert.That(
            page.Lines.Select(line => (line.Account, line.Customer.Kind, line.Customer.Name.Value, line.TaxNumber?.Value, line.Treatment, line.Rate?.Value)),
            Is.EqualTo(new[]
            {
                (accounts[0], CustomerKind.Person, "Aroha Ngata", Aroha, Treatment.ChosenRate, (decimal?)17.5m),
                (accounts[1], CustomerKind.Person, "Wiremu Parata", null, Treatment.NoTaxNumber, 45m),
                (accounts[2], CustomerKind.Organisation, "Kauri Holdings", Company, Treatment.Exempt, null),
                (accounts[3], CustomerKind.Person, "Hana Moana", Hana, Treatment.DefaultRate, 33m),
            }));
        Assert.That(
            page.Lines.Select(line => (line.Interest.Amount, line.TaxWithheld.Amount, line.ExemptInterest.Amount, line.InterestPayments, line.LastPaidOn)),
            Is.EqualTo(new[] { (5.82m, 1.02m, 0m, 1, Day(31)), (5.82m, 2.62m, 0m, 1, Day(31)), (0m, 0m, 5.82m, 1, Day(31)), (5.82m, 1.92m, 0m, 1, Day(31)) }));
        var report = await ReportOf("2026-12");
        Assert.That(
            (page.Lines.Sum(line => line.Interest.Amount), page.Lines.Sum(line => line.TaxWithheld.Amount), page.Lines.Sum(line => line.ExemptInterest.Amount)), Is.EqualTo(Sums(report)));
        Assert.That((await LinesOf("2026-12", after: accounts[2])).Lines.Select(line => line.Account), Is.EqualTo(new[] { accounts[3] }));
        Assert.That((await LinesOf("2026-11")).Lines, Is.Empty);
    }

    /// <summary>A customer who was taxed and is exempt when the last interest payment is made: the line says so, and has the last rate that was used.</summary>
    [Test]
    public async Task The_line_of_a_customer_who_became_exempt_has_both_sums_and_the_last_rate()
    {
        await Start();
        var customer = await CustomerWith(Given(Aroha, 17.5m));
        var account = await AccountOf(customer, 1940.71m);
        await CloseUpTo(Day(32));
        await SetTaxData(customer, Day(32), Given(Aroha, exempt: true));
        await PayOffCycle(account);

        var line = (await LinesOf("2026-12")).Lines.Single();

        Assert.That((line.Interest, line.TaxWithheld, line.ExemptInterest), Is.EqualTo((NzdOf(5.82m), NzdOf(1.02m), NzdOf(0.19m))));
        Assert.That((line.Treatment, line.Rate, line.TaxNumber), Is.EqualTo((Treatment.Exempt, TaxRate.Of(17.5m), TaxNumber.Of(Aroha))));
    }

    [Test]
    public async Task It_finds_a_difference()
    {
        await Start();
        var account = await AccountOf(await CustomerWithNoTaxData(), 1940.71m);
        await CloseUpTo(Day(32));
        WroteWrongInterest = true;
        var payment = (await PaymentsOf(account)).Single().InterestPaymentId;
        await AsTheOwner($"UPDATE core.Withholding SET Amount = 2.60 WHERE InterestPaymentId = {payment}");

        var report = await ReportOf("2026-12");

        Assert.That((report.TaxWithheld, report.TaxInGl, report.Difference, report.Agrees), Is.EqualTo((NzdOf(2.60m), NzdOf(2.62m), NzdOf(-0.02m), false)));
    }

    /// <summary>The tax is paid over to the tax office, and a tax that was wrong is given back to the account.</summary>
    [Test]
    public async Task A_payment_to_the_tax_office_and_a_credit_that_puts_a_tax_right_move_neither_figure()
    {
        await Start();
        var account = await AccountOf(await CustomerWithNoTaxData(), 1940.71m);
        await CloseUpTo(Day(32));
        await PostToTheGl(TaxPayable, Cash, 1.60m);
        await Credit(account, NzdOf(1.02m), TaxPayable);
        Assert.That(await BalanceOf(TaxPayable), Is.Zero);

        var report = await ReportOf("2026-12");

        Assert.That((report.TaxWithheld, report.TaxInGl, report.Agrees), Is.EqualTo((NzdOf(2.62m), NzdOf(2.62m), true)));
        Assert.That(report.GlAccounts, Is.EqualTo(new[] { new TaxOfAGlAccount(TaxPayable, NzdOf(2.62m), NzdOf(0m)) }));
    }

    /// <summary>The table "Two corporate accounts, by hand", of which the one in USD is paid 6.00 and taxed 1.68.</summary>
    [Test]
    public async Task Each_currency_has_a_report_of_its_own()
    {
        await Start(more: Usd);
        var payable = await Database.OpenTaxPayable(Usd, Clock);
        var product = await Database.OpenProduct(
            Usd, dayCount: DayCountWord.Of("actual365"), tiers: Tiers.Of([Tier.Of(Money.Zero(Usd), AnnualRate.Of(0.73m))]), clock: Clock, taxPayable: payable);
        var account = await Database.OpenAccount(product, await CustomerWith(Given("10000009"), CustomerKind.Organisation), Clock);
        await Credit(account, Money.Of(10_000m, Usd), await Database.OpenGlAccount(GlAccountType.Asset, Usd, clock: Clock));
        await CloseUpTo(Day(32));

        var (inUsd, inNzd) = (await ReportOf("2026-12", currency: Usd), await ReportOf("2026-12"));

        Assert.That((Sums(inUsd), inUsd.InterestPayments, inUsd.Agrees), Is.EqualTo(((6.00m, 1.68m, 0m), 1, true)));
        Assert.That(inUsd.GlAccounts, Is.EqualTo(new[] { new TaxOfAGlAccount(payable, Money.Of(1.68m, Usd), Money.Zero(Usd)) }));
        Assert.That((Sums(inNzd), inNzd.InterestPayments, inNzd.GlAccounts.Single().GlAccount), Is.EqualTo(((0m, 0m, 0m), 0, TaxPayable)));
        Assert.That((await LinesOf("2026-12", currency: Usd)).Lines.Single().Account, Is.EqualTo(account));
        Assert.That((await LinesOf("2026-12")).Lines, Is.Empty);
    }

    [Test]
    public async Task A_currency_with_no_books_is_unknown_and_one_with_no_tax_payable_has_an_empty_list_and_agrees()
    {
        await Start(more: Usd);
        var (yen, period) = (Currency.FromCode("JPY"), Period("2026-12", "2026-12"));

        Assert.That(await TaxReports.Read(yen, period, CancellationToken.None), Is.Null);
        Assert.That(await Lines.Read(yen, period, after: null, CancellationToken.None), Is.EqualTo(new TaxReportLinesAnswer.UnknownCurrency()));
        var report = await ReportOf("2026-12", currency: Usd);
        Assert.That((report.GlAccounts.Count, report.TaxInGl, report.Agrees), Is.EqualTo((0, Money.Zero(Usd), true)));
    }

    /// <summary>The interest payments are written past the code, one for each of 130 accounts.</summary>
    [Test]
    public async Task A_page_has_a_hundred_lines_and_says_whether_there_are_more()
    {
        await Start();
        WroteWrongInterest = true;
        var customer = await CustomerWithNoTaxData();
        var accounts = await Accounts(130, customer);
        await WritePayments(accounts, customer);

        var first = await LinesOf("2026-11");
        var second = await LinesOf("2026-11", after: first.Lines[^1].Account);

        Assert.That((first.Lines.Count, first.More, second.Lines.Count, second.More), Is.EqualTo((100, true, 30, false)));
        Assert.That(first.Lines.Concat(second.Lines).Select(line => line.Account), Is.EqualTo(accounts));
        Assert.That((await LinesOf("2026-11", after: accounts[29])).More, Is.False, "the last hundred, to the last one");
        Assert.That((await LinesOf("2026-11", after: accounts[^1])).Lines, Is.Empty);
    }

    /// <summary>In a period that has not closed an account may be paid between two reads. The first account of the core is, and moves no line of the second page.</summary>
    [Test]
    public async Task An_account_that_is_paid_between_two_reads_gives_no_line_twice()
    {
        await Start();
        WroteWrongInterest = true;
        var customer = await CustomerWithNoTaxData();
        var accounts = await Accounts(102, customer);
        await WritePayments([.. accounts.Skip(1)], customer);
        var first = await LinesOf("2026-11");
        await WritePayments([accounts[0]], customer);

        var second = await LinesOf("2026-11", after: first.Lines[^1].Account);

        Assert.That((first.Lines.Select(line => line.Account), first.More), Is.EqualTo((accounts.Skip(1).Take(100), true)));
        Assert.That((second.Lines.Select(line => line.Account), second.More), Is.EqualTo((new[] { accounts[101] }, false)));
    }

    [Test]
    public async Task The_lines_after_an_account_that_has_none_are_those_of_the_accounts_after_it_and_a_number_of_no_account_is_unknown()
    {
        await Start();
        WroteWrongInterest = true;
        var customer = await CustomerWithNoTaxData();
        var accounts = await Accounts(4, customer);
        await WritePayments([accounts[0], accounts[2], accounts[3]], customer);

        Assert.That((await LinesOf("2026-11", after: accounts[1])).Lines.Select(line => line.Account), Is.EqualTo(new[] { accounts[2], accounts[3] }));
        Assert.That(
            await Lines.Read(Nzd, Period("2026-11", "2026-11"), AccountNumber.Of("99-0001-0989981-001"), CancellationToken.None), Is.EqualTo(new TaxReportLinesAnswer.UnknownAccount()));
    }

    private TaxReportLinesReading Lines => new(
        InterestStore.Contexts(Database.Core), new ChartReading(LedgerStore.Contexts(Database.Core)), new AccountReading(AccountsStore.Contexts(Database.Core)),
        new AccountsWithProductsReading(AccountsStore.Contexts(Database.Core)), new CustomersReading(AccountsStore.Contexts(Database.Core)));

    private async Task<TaxReportPage> LinesOf(string month, AccountNumber? after = null, Currency? currency = null)
    {
        var answer = await Lines.Read(currency ?? Nzd, Period(month, month), after, CancellationToken.None);
        Assert.That(answer, Is.InstanceOf<TaxReportLinesAnswer.Found>());
        return ((TaxReportLinesAnswer.Found)answer).Page;
    }

    /// <summary>Opens so many accounts, and gives them in the order of their account ids.</summary>
    private async Task<IReadOnlyList<AccountNumber>> Accounts(int count, CustomerNumber customer)
    {
        var accounts = new List<AccountNumber>();
        for (var i = 0; i < count; i++)
        {
            accounts.Add(await Database.OpenAccount(Snzd, customer, Clock));
        }

        return accounts;
    }

    /// <summary>Writes an interest payment of 1.00 on 2026-11-01 for each account, with a withholding of zero, past the code that makes them, each with a posting that is no payment.</summary>
    private async Task WritePayments(IReadOnlyList<AccountNumber> accounts, CustomerNumber customer)
    {
        foreach (var _ in accounts)
        {
            await PostToTheGl(Cash, Pair.Payable, 1m);
        }

        var postings = await PostingsOf(PostingKind.Movement);
        await using var context = InterestStore.Contexts(Database.Core).Create();
        foreach (var (account, posting) in accounts.Zip(postings.TakeLast(accounts.Count)))
        {
            var id = (await IdOf(account)).Value;
            var payment = new InterestPaymentRecord
            {
                AccountId = id, BusinessDate = First, Currency = Nzd, AccruedInterest = Unrounded(1m), Amount = NzdOf(1m), PostingId = posting.Id.Value, OffCycle = false, PaidBy = "eod",
                PaidAt = Clock.GetUtcNow(),
            };
            context.InterestPayments.Add(payment);
            await context.SaveChangesAsync();
            context.Withholdings.Add(new WithholdingRecord
            {
                InterestPaymentId = payment.InterestPaymentId, AccountId = id, Currency = Nzd, CustomerNumber = customer.Value, TaxDataNumber = null, Treatment = Treatment.NoTaxNumber, Rate = 45m,
                Amount = NzdOf(0m), PostingId = null,
            });
        }

        await context.SaveChangesAsync();
    }

    private static (decimal Interest, decimal Tax, decimal Exempt) Sums(TaxReport report) => (report.Interest.Amount, report.TaxWithheld.Amount, report.ExemptInterest.Amount);

    private async Task<IReadOnlyList<AccountNumber>> FourCustomers() =>
    [
        await AccountOf(await CustomerWith(Given(Aroha, 17.5m), name: "Aroha Ngata"), 1940.71m),
        await AccountOf(await CustomerWithNoTaxData(name: "Wiremu Parata"), 1940.71m),
        await AccountOf(await CustomerWith(Given(Company, exempt: true), CustomerKind.Organisation, "Kauri Holdings"), 1940.71m),
        await AccountOf(await CustomerWith(Given(Hana), name: "Hana Moana"), 1940.71m),
    ];
}
