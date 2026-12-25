using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Platform;
using MyBank.Primitives;
using ProductCode = MyBank.Core.Products.Domain.ProductCode;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// Business that is drawn from a seed (CL6 R19). Each step is one request of a use case, and the closing of an account is a few, since it is
/// emptied first. The figures beside the core move only by what an answer said was done.
/// </summary>
public abstract partial class RandomBusinessFixture : ProofFixture
{
    private const int StepsOfADate = 300;

    private static readonly GlAccountNumber Savings1 = GlAccountNumber.Of("2020-NZD");
    private static readonly GlAccountNumber Cash2 = GlAccountNumber.Of("1010-USD");
    private static readonly GlAccountNumber Deposits2 = GlAccountNumber.Of("2010-USD");
    private static readonly GlAccountNumber Capital2 = GlAccountNumber.Of("3010-USD");

    /// <summary>The three liabilities that accounts stand under, in the order of their numbers.</summary>
    protected static readonly GlAccountNumber[] Liabilities = [Deposits1, Deposits2, Savings1];

    /// <summary>One run of the business: what it draws from, what it holds the core to be, and what it has done.</summary>
    protected sealed class Business
    {
        internal Business(ulong seed) => (Seed, Draws) = (seed, new SeededDraws(seed));

        /// <summary>What an answer said of a request, with its text without the ids that the database gave, and what follows from it when it was done.</summary>
        internal sealed record Answer(Told Told, string Text, Action WhenDone);

        /// <summary>A request that can be sent again as it was.</summary>
        internal sealed record Request(string Text, Func<Task<Answer>> Send)
        {
            public bool WasDone { get; set; }
        }

        internal ulong Seed { get; }

        internal SeededDraws Draws { get; }

        internal OwnFigures Figures { get; } = new();

        internal int Step { get; set; }

        internal BusinessDate Date { get; set; } = First;

        /// <summary>Every request that was sent, once each.</summary>
        internal List<Request> Requests { get; } = [];

        internal List<CustomerNumber> Customers { get; } = [];

        /// <summary>For each liability the product under it, by which accounts are opened.</summary>
        internal Dictionary<GlAccountNumber, ProductCode> Products { get; } = [];

        /// <summary>The accounts, in the order in which they were opened. A draw is from this order, and so the same on every machine.</summary>
        internal List<AccountNumber> Accounts { get; } = [];

        internal List<(PostingId Id, int Number, BusinessDate ValueDate, IReadOnlyList<OwnLine> Lines)> Posted { get; } = [];

        /// <summary>The trial balance of each business date that closed, as it was given then.</summary>
        internal List<(BusinessDate Date, string Text)> Closed { get; } = [];

        internal int Reversals { get; set; }

        internal int BackDated { get; set; }

        internal int Holds { get; set; }

        internal int ClosedAccounts { get; set; }

        internal int Refusals { get; set; }

        /// <summary>Each request with what it was answered, without the ids that the database gave.</summary>
        internal List<string> Told { get; } = [];

        /// <summary>Where the business is, for the message of an assertion.</summary>
        internal string At => $"seed {Seed}, step {Step}";

        /// <summary>The accounts that are so, in the order in which they were opened.</summary>
        internal IReadOnlyList<AccountNumber> That(Func<OwnAccount, bool> are) => [.. Accounts.Where(account => are(Figures.Accounts[account]))];
    }

    /// <summary>Makes a core of its own with 6 customers and 40 accounts, and does so many steps of business there. The business date closes after every 300.</summary>
    protected async Task<Business> DoBusiness(ulong seed, int steps)
    {
        var its = new Business(seed);
        await OpenTheCore(its);
        for (its.Step = 1; its.Step <= steps; its.Step++)
        {
            await TakeAStep(its);
            if (its.Step % StepsOfADate == 0)
            {
                await CloseTheDate(its);
            }
        }

        return its;
    }

    /// <summary>The trial balance of a business date that closed, as text.</summary>
    protected async Task<string> AtTheCloseOf(BusinessDate date)
    {
        var answer = await new TrialBalanceReading(Transactions()).AtTheCloseOf(date, CancellationToken.None);
        return answer is TrialBalanceAnswer.Found found ? string.Join("\n", TextOf(found.TrialBalance)) : answer.ToString();
    }

    /// <summary>A trial balance as text: a line for each currency with its totals, and one for each GL account.</summary>
    protected static IEnumerable<string> TextOf(TrialBalance balance) => balance.Currencies.SelectMany(currency => (string[])
    [
        $"{currency.Currency.Code}: {currency.Debits}, {currency.Credits}, {currency.DebitBalances}, {currency.CreditBalances}",
        .. currency.Rows.Select(row => $"{row.Number}: {row.Debits}, {row.Credits}, {row.Balance}"),
    ]);

    private async Task OpenTheCore(Business its)
    {
        await ACore(Usd);
        await Open(Savings1, GlAccountType.Liability, hasSubledger: true);
        await Open(Cash2, GlAccountType.Asset, Usd);
        await Open(Deposits2, GlAccountType.Liability, Usd, hasSubledger: true);
        await Open(Capital2, GlAccountType.Equity, Usd);
        foreach (var number in new[] { Cash1, Deposits1, Savings1, Capital1 })
        {
            its.Figures.Opened(number, Nzd);
        }

        foreach (var number in new[] { Cash2, Deposits2, Capital2 })
        {
            its.Figures.Opened(number, Usd);
        }

        foreach (var under in Liabilities)
        {
            its.Products.Add(under, await Product(CurrencyOf(under), under));
        }

        for (var n = 1; n <= 6; n++)
        {
            var opened = await OpenCustomer(RequestId.Of($"customer-{n}"), new CustomerContent(CustomerKind.Person, CustomerName.Of($"Customer {n}")));
            Assert.That(opened, Is.InstanceOf<OpenCustomerOutcome.Opened>(), its.At);
            its.Customers.Add(((OpenCustomerOutcome.Opened)opened).Number);
        }

        for (var n = 0; n < 40; n++)
        {
            await Ask(its, Opening(its, its.Draws.Of(its.Customers), Liabilities[n % Liabilities.Length]));
        }
    }

    private async Task CloseTheDate(Business its)
    {
        await Database.MoveTheBusinessDateOn(1, Clock);

        // Nothing was booked since the close, so the books at the close are the figures that the test holds now.
        var answer = await new TrialBalanceReading(Transactions()).AtTheCloseOf(its.Date, CancellationToken.None);
        var at = $"{its.At}: the trial balance of {its.Date}";
        Assert.That(answer, Is.InstanceOf<TrialBalanceAnswer.Found>(), at);
        var closed = ((TrialBalanceAnswer.Found)answer).TrialBalance;
        Assert.That(closed.Currencies.Select(currency => (currency.Currency, currency.IsBalanced)), Is.EqualTo(new[] { (Nzd, true), (Usd, true) }), at);
        Assert.That(
            closed.Currencies.SelectMany(currency => currency.Rows).Select(row => (row.Number, (row.Debits, row.Credits))),
            Is.EquivalentTo(its.Figures.GlAccounts.Select(own => (own.Key, own.Value))),
            at);
        its.Closed.Add((its.Date, string.Join("\n", TextOf(closed))));
        its.Date = its.Date.AddDays(1);
    }

    private async Task TakeAStep(Business its)
    {
        var draws = its.Draws;
        var held = its.That(account => account.Holds.Count > 0);
        var frozen = its.That(account => account.Freeze is not null);
        var dormant = its.That(account => account.State == AccountState.Dormant);
        var notClosed = its.That(account => account.State != AccountState.Closed);
        switch (draws.Between(1, 100))
        {
            case <= 16:
                await Ask(its, Debiting(its, draws.Of(its.Accounts), Cents(its, 150_000), ValueDate(its)));
                break;
            case <= 28:
                await Ask(its, Moving(its, draws.Of(its.Accounts), draws.Of(its.Accounts), Cents(its, 100_000), ValueDate(its)));
                break;
            case <= 36:
                await Ask(its, PostingToTheGl(its));
                break;
            case <= 44 when its.Posted.Count > 0:
                await Ask(its, Undoing(its, draws.Of(its.Posted)));
                break;
            case <= 52:
                await Send(its, draws.Of(its.Requests));
                break;
            case <= 58:
                await Ask(its, Holding(its, draws.Of(its.Accounts), Cents(its, 80_000)));
                break;
            case <= 63 when held.Count > 0:
                var account = draws.Of(held);
                await Ask(its, Releasing(its, account, draws.Of(HoldsOf(its, account))));
                break;
            case <= 65:
                await Ask(its, Freezing(its, draws.Of(its.Accounts), draws.OneIn(2) ? FreezeBlocks.AllActivity : FreezeBlocks.Debits));
                break;
            case <= 68 when frozen.Count > 0:
                await Ask(its, Lifting(its, draws.Of(frozen)));
                break;
            case <= 70:
                await Ask(its, Changing(its, draws.Of(its.Accounts), AccountState.Dormant));
                break;
            case <= 73 when dormant.Count > 0:
                await Ask(its, Changing(its, draws.Of(dormant), AccountState.Open));
                break;
            case <= 75:
                await Ask(its, Opening(its, draws.Of(its.Customers), draws.Of(Liabilities)));
                break;
            case 76 when notClosed.Count > 0:
                await EmptyAndClose(its, draws.Of(notClosed));
                break;
            default:
                await Ask(its, Crediting(its, draws.Of(its.Accounts), Cents(its, 200_000), ValueDate(its)));
                break;
        }
    }

    /// <summary>
    /// Takes from an account all that stands in the way of its closing, by requests of its own, and closes it. One to which a back-dated posting was booked on
    /// the business date is refused, by the figures of the test (PE6 R8), and stays open.
    /// </summary>
    private async Task EmptyAndClose(Business its, AccountNumber number)
    {
        var account = its.Figures.Accounts[number];
        if (account.Freeze is not null)
        {
            await Ask(its, Lifting(its, number));
        }

        foreach (var hold in HoldsOf(its, number))
        {
            await Ask(its, Releasing(its, number, hold));
        }

        if (account.State == AccountState.Dormant)
        {
            await Ask(its, Changing(its, number, AccountState.Open));
        }

        if (account.Balance.Amount != 0m)
        {
            await Ask(its, account.Balance.Amount > 0m ? Debiting(its, number, account.Balance.Amount, null) : Crediting(its, number, -account.Balance.Amount, null));
        }

        await Ask(its, Changing(its, number, AccountState.Closed));
        if (account.BackDatedOn == its.Date)
        {
            Assert.That(account.State, Is.EqualTo(AccountState.Open), $"{its.At}: {number} was closed on the day of a back-dated posting");
            Assert.That(its.Told[^1], Does.Contain(nameof(RestraintRefusal.BackDatedToday)));
            return;
        }

        Assert.That(account.State, Is.EqualTo(AccountState.Closed), $"{its.At}: {number} was emptied, and is not closed");
    }

    /// <summary>Sends a request of its own, which a later step may send again.</summary>
    private static async Task Ask(Business its, Business.Request request)
    {
        its.Requests.Add(request);
        await Send(its, request);
    }

    /// <summary>Sends a request, for the first time or again, and moves the figures by its answer. What was done is never done again, and is told so.</summary>
    private static async Task Send(Business its, Business.Request request)
    {
        Business.Answer answer;
        try
        {
            answer = await request.Send();
        }
        catch (Exception fault)
        {
            throw new InvalidOperationException($"{its.At}: {request.Text}: a fault.", fault);
        }

        its.Told.Add($"{request.Text}: {answer.Text}");
        Assert.That(answer.Told == Told.AlreadyDone, Is.EqualTo(request.WasDone), $"{its.At}: {its.Told[^1]}");
        switch (answer.Told)
        {
            case Told.Refused:
                its.Refusals++;
                break;
            case Told.Done:
                request.WasDone = true;
                answer.WhenDone();
                break;
        }
    }

    private Business.Request Crediting(Business its, AccountNumber account, decimal amount, BusinessDate? valueDate)
    {
        var (reference, money, cash) = Drawn(its, account, amount);
        return AccountPosting(
            its,
            $"{reference} credits {account} with {money}, value date {valueDate}",
            () => Credit(account, money, cash, reference, valueDate: valueDate),
            valueDate,
            new(cash, Side.Debit, money),
            new(its.Figures.Accounts[account].GlAccount, Side.Credit, money, account));
    }

    private Business.Request Debiting(Business its, AccountNumber account, decimal amount, BusinessDate? valueDate)
    {
        var (reference, money, cash) = Drawn(its, account, amount);
        return AccountPosting(
            its,
            $"{reference} debits {account} with {money}, value date {valueDate}",
            () => Debit(account, money, cash, reference, valueDate: valueDate),
            valueDate,
            new(its.Figures.Accounts[account].GlAccount, Side.Debit, money, account),
            new(cash, Side.Credit, money));
    }

    /// <summary>A transfer, in the currency of the account that the money leaves. The other may have another currency, or be the same account.</summary>
    private Business.Request Moving(Business its, AccountNumber from, AccountNumber to, decimal amount, BusinessDate? valueDate)
    {
        var (reference, money, _) = Drawn(its, from, amount);
        return AccountPosting(
            its,
            $"{reference} moves {money} from {from} to {to}, value date {valueDate}",
            () => Transfer(from, to, money, reference, valueDate: valueDate),
            valueDate,
            new(its.Figures.Accounts[from].GlAccount, Side.Debit, money, from),
            new(its.Figures.Accounts[to].GlAccount, Side.Credit, money, to));
    }

    /// <summary>The reversal of a posting, which may be reversed already or be a reversal itself.</summary>
    private Business.Request Undoing(Business its, (PostingId Id, int Number, BusinessDate ValueDate, IReadOnlyList<OwnLine> Lines) posting)
    {
        var reference = NextReference(its);
        IReadOnlyList<OwnLine> lines = [.. posting.Lines.Select(line => line with { Side = line.Side == Side.Debit ? Side.Credit : Side.Debit })];
        return new($"{reference} reverses the posting {posting.Number}", async () => Of(its, await Reverse(posting.Id, reference), posting.ValueDate, lines, () => its.Reversals++));
    }

    /// <summary>A GL posting between capital and cash. One in eight names a liability that accounts stand under, which only a posting to an account may.</summary>
    private Business.Request PostingToTheGl(Business its)
    {
        var (cash, capital, liability, currency) = its.Draws.OneIn(3) ? (Cash2, Capital2, Deposits2, Usd) : (Cash1, Capital1, Savings1, Nzd);
        var money = Money.Of(Cents(its, 500_000), currency);
        var other = its.Draws.OneIn(8) ? liability : capital;
        var (debited, credited) = its.Draws.OneIn(2) ? (cash, other) : (other, cash);
        var (reference, valueDate) = (NextReference(its), ValueDate(its));
        return new(
            $"{reference} debits {debited} and credits {credited} with {money}, value date {valueDate}",
            async () =>
            {
                var outcome = await new GlPostings(Transactions(), new PostingEngine(Taking, Clock), NullLogger<GlPostings>.Instance).Post(
                    reference, [PostingLine.Of(debited, Side.Debit, money), PostingLine.Of(credited, Side.Credit, money)], valueDate, null, AskedBy.Of("local"), CancellationToken.None);
                return outcome is GlPostingOutcome.Answered { Outcome: var answer }
                    ? Of(its, answer, valueDate, [new(debited, Side.Debit, money), new(credited, Side.Credit, money)], () => its.BackDated += valueDate is null ? 0 : 1)
                    : throw Unexpected(outcome);
            });
    }

    private Business.Request Holding(Business its, AccountNumber account, decimal amount)
    {
        var (request, money) = (NextRequest(its), Money.Of(amount, its.Figures.Accounts[account].Currency));
        return new($"{request} holds {money} of {account}", async () =>
        {
            var outcome = await PlaceHold(account, money, request);
            return outcome switch
            {
                PlaceHoldOutcome.Placed placed => Done(outcome, () =>
                {
                    its.Figures.Hold(Told.Done, account, placed.Id, money);
                    its.Holds++;
                }),
                PlaceHoldOutcome.AlreadyPlaced => Not(Told.AlreadyDone, outcome),
                PlaceHoldOutcome.Refused => Not(Told.Refused, outcome),
                _ => throw Unexpected(outcome),
            };
        });
    }

    private Business.Request Releasing(Business its, AccountNumber account, HoldId hold) => new($"releases a hold of {its.Figures.Accounts[account].Holds[hold]} of {account}", async () =>
    {
        var outcome = await ReleaseHold(hold);
        return outcome switch
        {
            ReleaseHoldOutcome.Released => Done(outcome, () => its.Figures.Release(Told.Done, account, hold)),
            ReleaseHoldOutcome.AlreadyReleased => Not(Told.AlreadyDone, outcome),
            _ => throw Unexpected(outcome),
        };
    });

    private Business.Request Freezing(Business its, AccountNumber account, FreezeBlocks blocks)
    {
        var request = NextRequest(its);
        return new($"{request} freezes {account} for {blocks}", async () =>
        {
            var outcome = await PlaceFreeze(account, blocks, request);
            return outcome switch
            {
                PlaceAccountFreezeOutcome.Placed placed => Done(outcome, () => its.Figures.Freeze(Told.Done, account, placed.Id)),
                PlaceAccountFreezeOutcome.AlreadyPlaced => Not(Told.AlreadyDone, outcome),
                PlaceAccountFreezeOutcome.Refused => Not(Told.Refused, outcome),
                _ => throw Unexpected(outcome),
            };
        });
    }

    /// <summary>The lifting of the account freeze that is in place on an account.</summary>
    private Business.Request Lifting(Business its, AccountNumber account)
    {
        var freeze = its.Figures.Accounts[account].Freeze!;
        return new($"lifts the account freeze of {account}", async () =>
        {
            var outcome = await LiftFreeze(freeze);
            return outcome switch
            {
                LiftAccountFreezeOutcome.Lifted => Done(outcome, () => its.Figures.Lift(Told.Done, account)),
                LiftAccountFreezeOutcome.AlreadyLifted => Not(Told.AlreadyDone, outcome),
                _ => throw Unexpected(outcome),
            };
        });
    }

    private Business.Request Changing(Business its, AccountNumber account, AccountState state)
    {
        var request = NextRequest(its);
        return new($"{request} makes {account} {state}", async () =>
        {
            var outcome = await ChangeState(account, state, request);
            return outcome switch
            {
                ChangeAccountStateOutcome.Changed => Done(outcome, () =>
                {
                    its.Figures.State(Told.Done, account, state);
                    its.ClosedAccounts += state == AccountState.Closed ? 1 : 0;
                }),
                ChangeAccountStateOutcome.AlreadyChanged => Not(Told.AlreadyDone, outcome),
                ChangeAccountStateOutcome.Refused => Not(Told.Refused, outcome),
                _ => throw Unexpected(outcome),
            };
        });
    }

    private static Currency CurrencyOf(GlAccountNumber liability) => liability == Deposits2 ? Usd : Nzd;

    private Business.Request Opening(Business its, CustomerNumber customer, GlAccountNumber under)
    {
        var (request, currency) = (NextRequest(its), CurrencyOf(under));
        return new($"{request} opens an account for {customer} under {under}", async () =>
        {
            var outcome = await OpenAccount(request, new AccountContent(customer, its.Products[under]));
            return outcome switch
            {
                OpenAccountOutcome.Opened opened => Done(outcome, () =>
                {
                    its.Figures.Opened(opened.Number, under, currency);
                    its.Accounts.Add(opened.Number);
                }),
                OpenAccountOutcome.AlreadyOpened => Not(Told.AlreadyDone, outcome),
                _ => throw Unexpected(outcome),
            };
        });
    }

    private static Business.Request AccountPosting(
        Business its, string text, Func<Task<AccountPostingOutcome>> send, BusinessDate? valueDate, params OwnLine[] lines) =>
        new(text, async () => Of(its, await send(), valueDate, lines, () => its.BackDated += valueDate is null ? 0 : 1));

    private static Business.Answer Of(Business its, AccountPostingOutcome outcome, BusinessDate? valueDate, IReadOnlyList<OwnLine> lines, Action count) => outcome switch
    {
        AccountPostingOutcome.Posted posted => Done(outcome, () => Posted(its, posted.PostingId, valueDate ?? its.Date, lines, count)),
        AccountPostingOutcome.AlreadyPosted => Not(Told.AlreadyDone, outcome),
        AccountPostingOutcome.Refused or AccountPostingOutcome.RefusedByTheLedger => Not(Told.Refused, outcome),
        _ => throw Unexpected(outcome),
    };

    private static Business.Answer Of(Business its, PostingOutcome outcome, BusinessDate? valueDate, IReadOnlyList<OwnLine> lines, Action count) => outcome switch
    {
        PostingOutcome.Posted posted => Done(outcome, () => Posted(its, posted.PostingId, valueDate ?? its.Date, lines, count)),
        PostingOutcome.AlreadyPosted => Not(Told.AlreadyDone, outcome),
        PostingOutcome.Refused => Not(Told.Refused, outcome),
        _ => throw Unexpected(outcome),
    };

    private static void Posted(Business its, PostingId id, BusinessDate valueDate, IReadOnlyList<OwnLine> lines, Action count)
    {
        its.Figures.Posting(Told.Done, lines);
        if (valueDate < its.Date)
        {
            its.Figures.BackDated(Told.Done, lines, its.Date);
        }

        its.Posted.Add((id, its.Posted.Count + 1, valueDate, lines));
        count();
    }

    private static Business.Answer Done(object outcome, Action whenDone) => new(Told.Done, WithoutIds(outcome), whenDone);

    private static Business.Answer Not(Told told, object outcome) => new(told, WithoutIds(outcome), () => { });

    /// <summary>An answer that the business never gets: "try again later" is one, since the test does one thing at a time.</summary>
    private static InvalidOperationException Unexpected(object outcome) => new($"The answer is {outcome}.");

    private static string WithoutIds(object outcome) => Ids().Replace(outcome.ToString()!, "$1 = its own");

    [GeneratedRegex(@"\b(PostingId|ReversedBy|Freeze|Id) = \d+")]
    private static partial Regex Ids();

    private static (PostingReference Reference, Money Money, GlAccountNumber Cash) Drawn(Business its, AccountNumber account, decimal amount)
    {
        var currency = its.Figures.Accounts[account].Currency;
        return (NextReference(its), Money.Of(amount, currency), currency == Usd ? Cash2 : Cash1);
    }

    /// <summary>The number of a request in the business, which makes its reference and its request id.</summary>
    private static int Next(Business its) => its.Requests.Count + 1;

    private static PostingReference NextReference(Business its) => PostingReference.Of($"RB-{Next(its)}");

    private static RequestId NextRequest(Business its) => RequestId.Of($"business-{Next(its)}");

    /// <summary>An amount of one cent at least, and of so many cents at most.</summary>
    private static decimal Cents(Business its, int most) => its.Draws.Between(1, most) / 100m;

    /// <summary>The holds of an account that are in place, in the order in which they were placed.</summary>
    private static IReadOnlyList<HoldId> HoldsOf(Business its, AccountNumber account) => [.. its.Figures.Accounts[account].Holds.Keys.OrderBy(hold => hold.Value)];

    /// <summary>From the second business date on, one in four requests has a value date before the business date.</summary>
    private static BusinessDate? ValueDate(Business its) =>
        its.Date == First || !its.Draws.OneIn(4) ? null : its.Date.AddDays(-its.Draws.Between(1, its.Closed.Count));
}
