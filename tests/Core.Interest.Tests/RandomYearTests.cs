using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Eod;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Interest.Accruals;
using MyBank.Core.Interest.Adjustments;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Interest.WriteOffs;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Interest.Tests.Support.WholeNumbers;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// Step 13 of the closing demo of PE: 399 business dates of business that is drawn from a seed, over accounts that open and close, with postings into the past,
/// reversals, rates and tax data that change, interest payments off the cycle and write-offs. Every date is closed by a tick of EOD, as the hosts compose it, and some
/// of the runs are stopped on the way and taken up again. Every interest payment, every tax and every write-off is held to a calculation that shares nothing with
/// the code of the bank.
/// </summary>
/// <remarks>What it does beside <see cref="TwoMonthsTests"/> is what takes long: many first days of a month, a 29 February, and runs that stop.</remarks>
public sealed class RandomYearTests : InterestFixture
{
    /// <summary>The first business date, 2027-03-01, and the last that closes, 2028-04-02, as days after 2026-10-31.</summary>
    private const int FirstDay = 121;
    private const int LastDay = 519;

    /// <summary>The most accounts that the test opens, those that it closes again among them.</summary>
    private const int MostAccounts = 24;

    /// <summary>The dormancy period of the product that sets one, in days.</summary>
    private const int DormancyDays = 30;

    /// <summary>So few that a step has some pages, and a run can stop between two of them.</summary>
    private const int AccountsInAPage = 6;

    private readonly List<OwnProduct> _products = [];
    private readonly List<OwnCustomer> _customers = [];
    private readonly List<OwnAccount> _accounts = [];
    private readonly List<Booked> _postings = [];

    /// <summary>What each step is to have counted for each business date, in the order of the steps.</summary>
    private readonly List<(BusinessDate Date, string Step, long Counted)> _steps = [];

    /// <summary>How often each thing happened that the rules are about.</summary>
    private readonly SortedDictionary<string, int> _happened = new(StringComparer.Ordinal);

    private Random _random = new();
    private Stop? _stop;

    [TestCase(20270301)]
    public async Task Every_interest_payment_and_every_tax_of_399_business_dates_is_what_the_test_works_out(int seed)
    {
        _random = new Random(seed);
        await Start(Day(FirstDay));
        await OpenTheFirstAccounts();
        await using var hosts = HostsWithEod(InSmallPages);

        for (var day = FirstDay; day <= LastDay;)
        {
            await DoBusiness(day);

            // Now and then nobody does anything for some days, and one request closes them all.
            var last = _random.Next(8) == 0 ? Math.Min(LastDay, day + _random.Next(1, 5)) : day;
            await Close(hosts, day, last);
            await TheBalancesAreThoseOfTheTest(last);
            if (Day(last).ToDateOnly().Day == 1 || last == LastDay)
            {
                Assert.That(await PastDaysOf(_accounts), Is.EqualTo(_accounts.SelectMany(account => account.DaysAsTheBooksStand(last))), $"after the close of {Day(last)}");
            }

            day = last + 1;
        }

        foreach (var account in _accounts)
        {
            Assert.That(await PaidTo(account.Number), Is.EqualTo(account.Paid), $"the interest payments of {account.Number}");
            Assert.That(await WithheldFrom(account.Number), Is.EqualTo(account.Withheld), $"the tax of {account.Number}");
            Assert.That(
                (await WriteOffsOf(account.Number)).Select(row => (row.BusinessDate, row.AccruedInterest.ToString(), row.Amount.Amount)), Is.EqualTo(account.WrittenOff), $"the write-offs of {account.Number}");
        }

        Assert.That((await Compare()).Agrees, Is.True);
        Assert.That(await RecordedSteps(), Is.EqualTo(_steps));
        await TheTaxReportsAreThoseOfTheTest();
        TheSeedDrewEnough();
    }

    /// <summary>What the seed drew has what the rules are about. A seed that makes too little of it proves too little.</summary>
    private void TheSeedDrewEnough()
    {
        _happened["interest payments"] = _accounts.Sum(account => account.Paid.Count);
        _happened["postings"] = _postings.Count;
        _happened["accounts"] = _accounts.Count;
        _happened["accounts paid nothing for a posting of the day"] = _accounts.Sum(account => account.TimesPassedOver);
        _happened["accounts made dormant"] = _accounts.Sum(account => account.TimesMadeDormant);
        _happened["accounts opened again"] = _accounts.Sum(account => account.TimesOpenedAgain);
        _happened["treatments"] = _accounts.SelectMany(account => account.Withheld).Select(its => its.Treatment).Distinct().Count();
        var drew = string.Join(", ", _happened.Select(its => $"{its.Key}: {its.Value}"));
        TestContext.Out.WriteLine(drew);
        Assert.Multiple(() =>
        {
            foreach (var (what, least) in new[]
            {
                ("interest payments", 120), ("postings", 400), ("accounts", 16), ("accounts paid nothing for a posting of the day", 3), ("accounts made dormant", 5),
                ("accounts opened again", 3), ("treatments", 4), ("reversals", 40), ("transfers", 20), ("postings from before an interest payment", 50),
                ("closed accounts", 4), ("closings refused for the interest", 2), ("changes of rates", 8), ("changes of tax data", 20), ("payments off the cycle", 10),
                ("payments off the cycle refused for a posting of the day", 3), ("write-offs", 2), ("credits from before a write-off", 1), ("requests for many dates", 20),
                ("days of an account with accrued interest below zero", 30), ("refused debits", 1), ("refused credits", 1), ("runs that failed", 10), ("runs asked to stop", 10),
                ("runs cut off", 2), ("stops at payInterest", 1), ("stops at accrueInterest", 1), ("stops at adjustInterest", 1), ("stops at makeDormant", 1), ("stops at proveBooks", 1),
            })
            {
                Assert.That(_happened.GetValueOrDefault(what), Is.GreaterThanOrEqualTo(least), $"{what}, of {drew}");
            }
        });
    }

    private void Happened(string what) => _happened[what] = _happened.GetValueOrDefault(what) + 1;

    /// <summary>Whether a thing that comes once in so many times comes now.</summary>
    private bool Once(int inSoMany) => _random.Next(inSoMany) == 0;

    private T One<T>(IReadOnlyList<T> of) => of[_random.Next(of.Count)];

    private List<OwnAccount> NotClosed => _accounts.FindAll(account => !account.IsClosed);

    private OwnProduct Tiered => _products[1];

    private OwnProduct Quiet => _products[2];

    private async Task OpenTheFirstAccounts()
    {
        (long From, long Rate)[] tiers = [(0, 1_825), (1_000_000, 3_650), (5_000_000, 5_475)];
        _products.Add(new(Snzd, [(0, 3_650)]));
        _products.Add(new(await Product(TiersInMoney(tiers)), tiers));
        _products.Add(new(await Product(Rate(2.5m), dormancyPeriod: DormancyPeriod.Of(DormancyDays)), [(0, 2_500)], DormancyDays));
        for (var at = 0; at < 12; at++)
        {
            await OpenAnAccount(FirstDay, _products[at % 3]);
        }
    }

    /// <summary>Opens an account of a customer that is there or of a new one, and credits it.</summary>
    private async Task OpenAnAccount(int day, OwnProduct product)
    {
        if (_customers.Count == 0 || !Once(3))
        {
            var kind = _customers.Count % 2 == 0 ? CustomerKind.Person : CustomerKind.Organisation;
            _customers.Add(new OwnCustomer(await CustomerWithNoTaxData(kind), kind));
        }

        var customer = One(_customers);
        var account = new OwnAccount(await Database.OpenAccount(product.Code, customer.Number, Clock), product, customer, day);
        _accounts.Add(account);
        await CreditIt(account, _random.NextInt64(1, product == Tiered ? 6_000_000 : 500_000), day, day);
    }

    /// <summary>The business of one business date.</summary>
    private async Task DoBusiness(int day)
    {
        for (var left = _random.Next(6); left > 0; left--)
        {
            var account = One(NotClosed);
            if (account.Product != Quiet || Once(8))
            {
                await UseIt(account, day);
            }
        }

        if (Day(day).ToDateOnly().Day == 1)
        {
            await TakeBackFromSome(day);
        }

        foreach (var account in _accounts.FindAll(account => account.IsDormant))
        {
            await UseTheDormant(account, day);
        }

        foreach (var account in NotClosed)
        {
            await WriteItOff(account, day);
        }

        if (Once(5))
        {
            await GiveOtherTaxData(_random, One(_customers), day);
            Happened("changes of tax data");
        }

        if (Once(25))
        {
            await ChangeRatesOf(One(_products), day);
        }

        if (Once(5))
        {
            // Now and then one to which something was booked today that counts from an earlier day: it is refused.
            var late = NotClosed.FindAll(account => account.WasBackDatedOn(day));
            await PayItOffTheCycle(One(late.Count > 0 && Once(2) ? late : NotClosed), day);
        }

        if (Once(25) && NotClosed.FindAll(account => !account.WasBackDatedOn(day)) is { Count: > 6 } some)
        {
            await CloseIt(One(some), day);
        }

        if (Once(25) && _accounts.Count < MostAccounts)
        {
            await OpenAnAccount(day, One(_products));
        }
    }

    /// <summary>One posting to an account, or none when what is drawn cannot be.</summary>
    private async Task UseIt(OwnAccount account, int day)
    {
        var from = Math.Max(account.OpenedOn, day - _random.Next(1, 61));
        var cents = _random.NextInt64(1, account.Product == Tiered ? 3_000_000 : 400_000);
        switch (_random.Next(12))
        {
            case 0 or 1 or 2:
                await CreditIt(account, cents, day, day);
                break;
            case 3 or 4 when from < day:
                await CreditIt(account, cents, day, from);
                break;
            case 5 or 6 when account is { IsDormant: false, Balance: > 1 }:
                await DebitIt(account, _random.NextInt64(1, account.Balance), day, day);
                break;
            case 7 when account is { IsDormant: false, Balance: > 1 } && from < day:
                await DebitIt(account, _random.NextInt64(1, account.Balance), day, from);
                break;
            case 8 or 9 when account is { IsDormant: false, Balance: > 1 }:
                await TransferFrom(account, day);
                break;
            case 10 or 11:
                await ReverseOne(_postings, day);
                break;
            default:
                break;
        }
    }

    private async Task CreditIt(OwnAccount account, long cents, int day, int from)
    {
        var made = new Made(await Credit(account.Number, cents / 100m, from == day ? null : Day(from)), day, from, cents);
        account.Uses(made);
        Book(made.Id!, (account, made));
    }

    private async Task DebitIt(OwnAccount account, long cents, int day, int from)
    {
        var made = new Made(await Debit(account.Number, cents / 100m, from == day ? null : Day(from)), day, from, -cents);
        account.Uses(made);
        Book(made.Id!, (account, made));
    }

    private async Task TransferFrom(OwnAccount account, int day)
    {
        var to = One(NotClosed.FindAll(other => other != account));
        var from = Once(2) ? day : Math.Max(Math.Max(account.OpenedOn, to.OpenedOn), day - _random.Next(1, 61));
        var cents = _random.NextInt64(1, account.Balance);
        var id = await Transfer(account.Number, to.Number, cents / 100m, from == day ? null : Day(from));
        var (taken, given) = (new Made(id, day, from, -cents), new Made(id, day, from, cents));
        account.Uses(taken);
        to.Uses(given);
        Book(id, (account, taken), (to, given));
        Happened("transfers");
    }

    /// <summary>Reverses one of these postings, when there is one that can be: a closed account takes nothing.</summary>
    private async Task ReverseOne(IEnumerable<Booked> postings, int day)
    {
        if (postings.Where(posting => !posting.IsReversed && !posting.Lines.Any(line => line.Account.IsClosed)).ToList() is not { Count: > 0 } all)
        {
            return;
        }

        var reversed = One(all);
        reversed.IsReversed = true;
        var id = await Reverse(reversed.Id);
        foreach (var (account, made) in reversed.Lines)
        {
            var back = new Made(id, day, made.Value, -made.Cents) { Reverses = true };
            account.Postings.Add(back);
            NoteWhenItCountsFromBeforeAPayment(account, back);
        }

        Happened("reversals");
    }

    private void Book(PostingId id, params (OwnAccount Account, Made Made)[] lines)
    {
        _postings.Add(new Booked(id, lines));
        foreach (var (account, made) in lines)
        {
            NoteWhenItCountsFromBeforeAPayment(account, made);
        }
    }

    private void NoteWhenItCountsFromBeforeAPayment(OwnAccount account, Made made)
    {
        if (account.Paid.Any(payment => payment.Date > Day(made.Value) && payment.Date <= Day(made.Booked)))
        {
            Happened("postings from before an interest payment");
        }
    }

    /// <summary>
    /// On a first of a month, before the pay step comes: takes back an old credit of some accounts, or debits them from an earlier day. So they are not paid on it.
    /// </summary>
    private async Task TakeBackFromSome(int day)
    {
        foreach (var account in NotClosed.FindAll(account => account is { IsDormant: false, Balance: > 1 } && account.OpenedOn < day - 5 && account.Accrued(day - 1) >= HalfACent))
        {
            switch (_random.Next(12))
            {
                case 0:
                    await DebitIt(account, _random.NextInt64(1, account.Balance), day, day - _random.Next(1, 6));
                    break;
                case 1:
                    await ReverseOne(_postings.FindAll(posting => posting.Lines is [{ Made: { Cents: > 0 } made } line] && line.Account == account && made.Value < day), day);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Draws whether an operator makes a dormant account open again, whether it is credited, and whether a debit of it is asked for, which is refused.</summary>
    private async Task UseTheDormant(OwnAccount account, int day)
    {
        switch (_random.Next(40))
        {
            case 0:
                await OpenAgain(account, day);
                break;
            case 1:
                await CreditIt(account, 1_234, day, day);
                break;
            case 2 when account.Balance > 1:
                Assert.That(await AskForADebit(account.Number, 0.01m), Is.EqualTo(new AccountPostingOutcome.Refused(new AccountPostingRefusal.AccountDormant(account.Number))));
                Happened("refused debits");
                break;
            default:
                break;
        }
    }

    private async Task OpenAgain(OwnAccount account, int day)
    {
        await ChangeState(account.Number, AccountState.Open);
        account.IsOpenedAgain(day);
    }

    /// <summary>Draws whether an operator writes off what an account has accrued below zero, and whether a credit that counts from before the last write-off comes.</summary>
    private async Task WriteItOff(OwnAccount account, int day)
    {
        if (account.WrittenOff.Count > 0 && account.WrittenOff[^1].Date < Day(day) && account.WrittenOff[^1].Date > Day(day - 10) && account.OpenedOn < day - 20 && Once(4))
        {
            await CreditIt(account, _random.NextInt64(1, 200_000), day, day - _random.Next(11, 21));
            Happened("credits from before a write-off");
        }

        var accrued = account.Accrued(day - 1);
        if (accrued > -HalfACent)
        {
            return;
        }

        Happened("days of an account with accrued interest below zero");
        if (!Once(12))
        {
            return;
        }

        var outcome = await WriteOff(account.Number, expected: NzdOf(Cents(-accrued) / 100m));
        if (account.WasBackDatedOn(day))
        {
            Assert.That(outcome, Is.EqualTo(new WriteOffOutcome.BackDatedToday(Day(day))));
            return;
        }

        Assert.That(outcome, Is.InstanceOf<WriteOffOutcome.WrittenOff>());
        account.IsWrittenOff(day);
        Happened("write-offs");
    }

    private async Task ChangeRatesOf(OwnProduct product, int day)
    {
        var from = day + _random.Next(1, 21);
        long NewRate() => Once(8) ? 0 : _random.NextInt64(1, 9_000);
        var second = _random.NextInt64(1, 2_000_000);
        (long From, long Rate)[] tiers = Once(2) ? [(0, NewRate())] : [(0, NewRate()), (second, NewRate()), (second + _random.NextInt64(1, 4_000_000), NewRate())];
        await ChangeRates(product.Code, Day(from), TiersInMoney(tiers));
        product.ChangesRates(from, tiers);
        Happened("changes of rates");
    }

    /// <summary>Asks for an interest payment off the cycle, which is paid, refused, or finds nothing to pay.</summary>
    private async Task PayItOffTheCycle(OwnAccount account, int day)
    {
        var outcome = await PayOffCycle(account.Number);
        if (account.Accrued(day - 1) < HalfACent)
        {
            Assert.That(outcome, Is.EqualTo(new PayOffCycleOutcome.NothingToPay()), $"{account.Number} on {Day(day)}");
        }
        else if (account.WasBackDatedOn(day))
        {
            Assert.That(outcome, Is.EqualTo(new PayOffCycleOutcome.BackDatedToday(Day(day))), $"{account.Number} on {Day(day)}");
            Happened("payments off the cycle refused for a posting of the day");
        }
        else
        {
            Assert.That(outcome, Is.InstanceOf<PayOffCycleOutcome.Paid>(), $"{account.Number} on {Day(day)}");
            Assert.That(account.IsPaidAll(day), Is.True);
            Happened("payments off the cycle");
        }
    }

    /// <summary>Closes an account as an operator does: what it has accrued is paid or written off, it is emptied, and then closed.</summary>
    private async Task CloseIt(OwnAccount account, int day)
    {
        var accrued = account.Accrued(day - 1);
        if (Math.Abs(accrued) >= HalfACent)
        {
            Assert.That(await AskFor(AccountState.Closed, account.Number), Is.InstanceOf<StateChangeOutcome.AccruedInterest>(), $"{account.Number} on {Day(day)}");
            Happened("closings refused for the interest");
            if (accrued > 0)
            {
                await PayItOffTheCycle(account, day);
            }
            else
            {
                Assert.That(await WriteOff(account.Number, expected: NzdOf(Cents(-accrued) / 100m)), Is.InstanceOf<WriteOffOutcome.WrittenOff>(), $"{account.Number} on {Day(day)}");
                account.IsWrittenOff(day);
                Happened("write-offs");
            }
        }

        if (account.IsDormant)
        {
            await OpenAgain(account, day);
        }

        if (account.Balance > 0)
        {
            await DebitIt(account, account.Balance, day, day);
        }
        else if (account.Balance < 0)
        {
            await CreditIt(account, -account.Balance, day, day);
        }

        Assert.That(
            await AskFor(AccountState.Closed, account.Number),
            Is.EqualTo(new StateChangeOutcome.Answered(new ChangeAccountStateOutcome.Changed(AccountState.Open, AccountState.Closed))), $"{account.Number} on {Day(day)}");
        account.Closes(day);
        Happened("closed accounts");
        Assert.That(await AskForACredit(account), Is.EqualTo(new AccountPostingOutcome.Refused(new AccountPostingRefusal.AccountClosed(account.Number))));
        Happened("refused credits");
    }

    /// <summary>The steps of the hosts, with small pages. The adjustment step has one for each account.</summary>
    private EodSteps InSmallPages(IServiceProvider hosts) => EodSteps.OfTheBank(
        Paying(AccountsInAPage, new EachPage<Paying>(PageCommitted)),
        Accruing(AccountsInAPage, new EachPage<Accruing>(PageCommitted)),
        Adjusting(1, new EachPage<Adjusting>(PageCommitted)),
        MakingDormant(AccountsInAPage, new EachPage<MakingDormant>(PageCommitted)),
        hosts.GetRequiredService<BooksProving>());

    private void PageCommitted() => _stop?.PageCommitted();

    /// <summary>
    /// Asks for the close of the dates from one to another by one request, and has EOD close them. When that is one date, its run may be stopped on the way, once or
    /// more: then the date stays closing and the core takes no business, until a later tick takes the run up again.
    /// </summary>
    private async Task Close(ServiceProvider hosts, int first, int last)
    {
        var closes = Enumerable.Range(first, last - first + 1).Select(OwnClose).ToList();
        Assert.That(await hosts.GetRequiredService<CloseRequesting>().Request(Day(last), "local", CancellationToken.None), Is.InstanceOf<RequestCloseOutcome.Recorded>());
        if (first < last)
        {
            Happened("requests for many dates");
        }
        else
        {
            for (var often = Day(first).ToDateOnly().Day == 1 ? 2 : 6; Once(often) && await IsStopped(hosts, first, closes[0]);)
            {
            }
        }

        await Tick(hosts);
        Assert.That(await Today(), Is.EqualTo(Day(last + 1)));
    }

    private static Task Tick(ServiceProvider hosts) => hosts.GetRequiredService<EodTick>().Run(CancellationToken.None, CancellationToken.None);

    /// <summary>What the close of a day is to do, by the calculation of the test: which accounts it pays, accrues for, adjusts and makes dormant.</summary>
    private OwnClosing OwnClose(int day)
    {
        var paid = Day(day).ToDateOnly().Day == 1 ? _accounts.FindAll(account => account.IsPaid(day)) : [];
        var (earning, adjusted, due) = (NotClosed, NotClosed.FindAll(account => account.WasBackDatedOn(day)), _accounts.FindAll(account => account.IsDue(day)));
        due.ForEach(account => account.IsMadeDormant());
        _steps.AddRange(
        [
            (Day(day), "payInterest", paid.Count), (Day(day), "accrueInterest", earning.Count), (Day(day), "adjustInterest", adjusted.Count), (Day(day), "makeDormant", due.Count),
            (Day(day), "proveBooks", 0),
        ]);
        return new OwnClosing(paid, earning, adjusted, due);
    }

    /// <summary>Makes a tick of EOD that does not come to the end of the run, in one of three ways.</summary>
    /// <returns>Whether the run stopped. One that is to stop after more pages than it has does not.</returns>
    private async Task<bool> IsStopped(ServiceProvider hosts, int day, OwnClosing closing)
    {
        string how;
        if (Once(2))
        {
            // The store refuses a row of a step. The page that has it is rolled back, and those before it stay.
            (string Table, List<OwnAccount> Accounts)[] steps =
                [("InterestPayment", closing.Paid), ("Accrual", closing.Earning), ("InterestAdjustment", closing.Adjusted), ("AccountStateChange", closing.MadeDormant)];
            var could = steps.Where(step => step.Accounts.Count > 0).ToList();
            var (table, refused) = ("ProofRun", "ProofRunId < 0");
            if (could.Count > 0 && !Once(6))
            {
                // The interest payments of a month come once in it, so they are the first choice then.
                var step = closing.Paid.Count > 0 && Once(2) ? could[0] : One(could);
                (table, refused) = (step.Table, $"AccountId <> {(await IdOf(One(step.Accounts).Number)).Value}");
            }

            await CutOff(table, refused);
            await Tick(hosts);
            await CutOffNoMore(table);
            how = "runs that failed";
        }
        else
        {
            using var stop = new Stop(_random.Next(1, 13), cutsOff: Once(3));
            _stop = stop;
            try
            {
                await hosts.GetRequiredService<EodTick>().Run(stop.Asked, stop.CutOff);
            }
            catch (OperationCanceledException) when (stop.CutOff.IsCancellationRequested)
            {
                // The host is gone, wherever the run was.
            }

            _stop = null;
            how = stop.CutOff.IsCancellationRequested ? "runs cut off" : "runs asked to stop";
        }

        if (await Today() != Day(day))
        {
            return false;
        }

        // Where it stands is read, and not foretold: an earlier attempt may have written the row that the store refuses now.
        var runs = hosts.GetRequiredService<RunReading>();
        var run = (await runs.Read(Day(day), CancellationToken.None))!;
        Assert.That(run.State, Is.EqualTo(RunState.UnderWay), $"{Day(day)}: {how}");
        Assert.That(await AskForACredit(NotClosed[0]), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()), $"{Day(day)}: {how}");
        Happened(how);
        if (runs.StandsAt(run) is { Step.Value: var at })
        {
            Happened($"stops at {at}");
        }

        return true;
    }

    /// <summary>
    /// The kept balance, the state and the accrued interest of each account, and since when it is unused, are those of the test. Of a closed account only the first two count: one
    /// that was closed on the day on which it was opened never accrued anything.
    /// </summary>
    private async Task TheBalancesAreThoseOfTheTest(int day)
    {
        await using var connection = new SqlConnection(Database.Core);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT account.AccountNumber, balance.KeptBalance, balance.AccountState, balance.UnusedSince, interest.Amount FROM core.Account AS account " +
            "INNER JOIN core.AccountBalance AS balance ON balance.AccountId = account.AccountId LEFT JOIN core.AccruedInterest AS interest ON interest.AccountId = account.AccountId " +
            "ORDER BY account.AccountId",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        var kept = new List<(string Account, decimal Balance, string State, DateOnly? UnusedSince, decimal? Accrued)>();
        while (await reader.ReadAsync())
        {
            var isClosed = reader.GetString(2) == "closed";
            kept.Add((reader.GetString(0), reader.GetDecimal(1), reader.GetString(2), isClosed ? null : reader.GetFieldValue<DateOnly>(3), isClosed ? null : reader.GetDecimal(4)));
        }

        Assert.That(
            kept,
            Is.EqualTo(_accounts.Select(account => (
                account.Number.Value,
                account.Balance / 100m,
                account.IsClosed ? "closed" : account.IsDormant ? "dormant" : "open",
                account.IsClosed ? (DateOnly?)null : Day(account.UnusedSince).ToDateOnly(),
                account.IsClosed ? (decimal?)null : account.Accrued(day) / 100_000_000m))),
            $"after the close of {Day(day)}");
    }

    /// <summary>What each step counted for each business date, in the order in which they began.</summary>
    private async Task<IReadOnlyList<(BusinessDate Date, string Step, long Counted)>> RecordedSteps()
    {
        await using var context = EodStore.Contexts(Database.Core).Create();
        var rows = await context.StepsBegun.AsNoTracking()
            .Join(context.StepsEnded, begun => begun.EodStepId, ended => ended.EodStepId, (begun, ended) => new { begun.EodStepId, begun.BusinessDate, begun.Step, ended.Counted })
            .OrderBy(row => row.EodStepId).ToListAsync();
        return rows.ConvertAll(row => (row.BusinessDate, row.Step, row.Counted));
    }

    /// <summary>The tax report of each of twelve months, and that of all of them, add up what the test worked out.</summary>
    private async Task TheTaxReportsAreThoseOfTheTest()
    {
        var all = _accounts.SelectMany(account => account.Paid.Zip(account.Withheld, (paid, withheld) => (paid.Date, paid.Amount, withheld.Rate, withheld.Tax))).ToList();
        var months = Enumerable.Range(0, 12).Select(month => new DateOnly(2027, 4, 1).AddMonths(month)).ToList();
        foreach (var (first, last) in months.Select(month => (month, month)).Append((months[0], months[^1])))
        {
            var its = all.FindAll(one => one.Date.ToDateOnly() >= first && one.Date.ToDateOnly() < last.AddMonths(1));
            var report = await ReportOf($"{first:yyyy-MM}", $"{last:yyyy-MM}");
            Assert.That(
                (report.Interest.Amount, report.TaxWithheld.Amount, report.ExemptInterest.Amount, report.InterestPayments, report.PeriodClosed, report.Agrees),
                Is.EqualTo((its.Where(one => one.Rate is not null).Sum(one => one.Amount), its.Sum(one => one.Tax), its.Where(one => one.Rate is null).Sum(one => one.Amount), its.Count, true, true)),
                $"{first:yyyy-MM} to {last:yyyy-MM}");
        }
    }

    /// <summary>A posting of the test's, with the line that it gave each account that it names.</summary>
    private sealed record Booked(PostingId Id, IReadOnlyList<(OwnAccount Account, Made Made)> Lines)
    {
        public bool IsReversed { get; set; }
    }

    /// <summary>The accounts of the close of one business date, by what each step is to do.</summary>
    private sealed record OwnClosing(List<OwnAccount> Paid, List<OwnAccount> Earning, List<OwnAccount> Adjusted, List<OwnAccount> MadeDormant);

    /// <summary>A stop of the host, once so many pages of a run have committed: it is asked to stop, or is gone at once.</summary>
    private sealed class Stop(int pages, bool cutsOff) : IDisposable
    {
        private readonly CancellationTokenSource _asked = new();
        private readonly CancellationTokenSource _cutOff = new();
        private int _left = pages;

        public CancellationToken Asked => _asked.Token;

        public CancellationToken CutOff => _cutOff.Token;

        public void PageCommitted()
        {
            if (--_left != 0)
            {
                return;
            }

            _asked.Cancel();
            if (cutsOff)
            {
                _cutOff.Cancel();
            }
        }

        public void Dispose()
        {
            _asked.Dispose();
            _cutOff.Dispose();
        }
    }
}
