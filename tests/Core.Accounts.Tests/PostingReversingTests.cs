using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL7 R16 and R20: reversing a posting, whether or not it names an account.</summary>
public sealed class PostingReversingTests : AccountPostingFixture
{
    [Test]
    public async Task The_reversal_of_a_credit_takes_the_money_back()
    {
        await OnTheSharedDatabase();
        var (cash, deposits) = (await Cash(), await Deposits());
        var account = await NewAccount(deposits);
        var credit = await Posted(Credit(account, NzdOf(500m), cash));

        var reversal = await Posted(Reverse(credit.Id, narrative: "Booked wrongly"));

        Assert.That((reversal.Kind, reversal.AskedBy, reversal.Narrative, reversal.Reverses), Is.EqualTo((PostingKind.Movement, "local", Narrative.Of("Booked wrongly"), credit.Id)));
        Assert.That(reversal.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(cash, Side.Credit, NzdOf(500m)),
            PostingLine.Of(deposits, Side.Debit, NzdOf(500m), await IdOf(account), LineNumber.Of(2)),
        }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2)));
        var after = (await Postings.Read(credit.Id, CancellationToken.None))!;
        Assert.That(after.Lines, Is.EqualTo(credit.Lines));
        Assert.That(after with { Lines = credit.Lines }, Is.EqualTo(credit with { ReversedBy = reversal.Id }));
        Assert.That(ReversingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, $"Posted {reversal.Id}, {reversal.Reference}: a reversal of the posting {credit.Id} on {account}, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."),
        }));
    }

    [TestCase(PostingKind.Interest)]
    [TestCase(PostingKind.Accrual)]
    [TestCase(PostingKind.Tax)]
    public async Task A_posting_of_the_banks_own_is_not_reversed(PostingKind kind)
    {
        await InFastForward();
        var account = await AccountWith(NzdOf(100m));
        var its = await OfTheBanksOwn(kind, account);

        await Refuses(Refused(new AccountPostingRefusal.NotAMovement(kind)), reference => Reverse(its.Id, reference), account);

        Assert.That(ReversingLog.Entries.Single().Message, Does.EndWith(": notAMovement."));
    }

    /// <summary>MG3 R10: a balance that was brought wrongly is put right as money, and never by a reversal.</summary>
    [Test]
    public async Task An_opening_posting_is_not_reversed()
    {
        await InFastForward();
        var opened = await new GlOpeningPostings(Transactions(), Taking, new PostingEngine(Taking, Clock), NullLogger<GlOpeningPostings>.Instance).Post(
            BatchNumber.Of(1), First.AddDays(-1), await Cash(), NzdOf(500m), await Cash(), AskedBy.Of("load"), CancellationToken.None);
        Assert.That(opened, Is.InstanceOf<GlOpeningPostingOutcome.Posted>());

        await Refuses(
            Refused(new AccountPostingRefusal.NotAMovement(PostingKind.Opening)), reference => Reverse(((GlOpeningPostingOutcome.Posted)opened).PostingId, reference));
    }

    [Test]
    public async Task A_reversal_reads_in_its_own_transaction_and_takes_no_second_connection()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(5m), cash));
        var reversing = new PostingReversing(Transactions(), Taking, new PostingEngine(Taking, Clock), PostingsWithNoConnection, ReversingLog);
        AccountPostingOutcome? outcome = null;

        Assert.That(async () => outcome = await reversing.Reverse(NewReference(), credit.Id, null, AskedBy.Of("local"), CancellationToken.None), Throws.Nothing);

        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2)));
    }

    [Test]
    public async Task The_reversal_of_a_transfer_moves_the_money_back()
    {
        await OnTheSharedDatabase();
        var (first, second) = (await AccountWith(NzdOf(100m)), await NewAccount());
        var transfer = await Posted(Transfer(first, second, NzdOf(40m)));

        var reversal = await Posted(Reverse(transfer.Id));

        Assert.That(await BalanceRow(first), Is.EqualTo(Holds(NzdOf(100m), 3)));
        Assert.That(await BalanceRow(second), Is.EqualTo(Holds(NzdOf(0m), 2)));
        Assert.That(ReversingLog.Entries.Single().Message, Does.Contain($"a reversal of the posting {transfer.Id} on {first} and {second}, booked"));
        Assert.That(reversal.Lines.Select(line => line.Side), Is.EqualTo(new[] { Side.Credit, Side.Debit }));
    }

    [Test]
    public async Task A_reversal_may_leave_an_account_below_zero_which_then_takes_a_credit_and_no_debit()
    {
        await OnTheSharedDatabase();
        var (cash, account) = (await Cash(), await NewAccount());
        var credit = await Posted(Credit(account, NzdOf(100m), cash));
        await Posted(Debit(account, NzdOf(80m), cash));

        await Posted(Reverse(credit.Id));

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(-80m), 3)));
        await Refuses(Refused(new AccountPostingRefusal.InsufficientFunds(NzdOf(-80m))), reference => Debit(account, NzdOf(0.01m), cash, reference), account);
        await Posted(Credit(account, NzdOf(80m), cash));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 4)));
    }

    [Test]
    public async Task On_a_later_day_a_reversal_keeps_the_value_date_of_the_posting()
    {
        await InFastForward();
        var credit = await Posted(Credit(await NewAccount(), NzdOf(1m), await Cash()));
        await OnDay(3);

        var reversal = await Posted(Reverse(credit.Id));

        Assert.That((reversal.BookingDate, reversal.ValueDate), Is.EqualTo((First.AddDays(2), First)));
    }

    [Test]
    public async Task A_GL_posting_is_reversed_by_the_same_use_case()
    {
        await OnTheSharedDatabase();
        var (cash, capital) = (await Cash(), await Database.OpenGlAccount(GlAccountType.Equity, Nzd, clock: Clock));
        var posting = await GlPosting(capital, cash, NzdOf(100m));

        var reversal = await Posted(Reverse(posting.Id));

        Assert.That(reversal.Lines, Is.EqualTo(new[] { PostingLine.Of(cash, Side.Credit, NzdOf(100m)), PostingLine.Of(capital, Side.Debit, NzdOf(100m)) }));
        Assert.That(await BalanceOf(cash), Is.EqualTo(NzdOf(0m)));
        Assert.That(ReversingLog.Entries.Single().Message, Is.EqualTo(
            $"Posted {reversal.Id}, {reversal.Reference}: a reversal of the posting {posting.Id}, booked on 2030-01-01 with the value date 2030-01-01, which local asked for."));
    }

    [Test]
    public async Task What_cannot_be_reversed_is_refused_for_the_ledgers_reason_and_moves_nothing()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var credit = await Posted(Credit(account, NzdOf(1m), await Cash()));
        var reversal = await Posted(Reverse(credit.Id));

        await Refuses(RefusedByTheLedger(new RefusalReason.UnknownPosting()), reference => Reverse(PostingId.Of(long.MaxValue), reference), account);
        await Refuses(RefusedByTheLedger(new RefusalReason.IsAReversal()), reference => Reverse(reversal.Id, reference), account);
        await Refuses(RefusedByTheLedger(new RefusalReason.AlreadyReversed(reversal.Id)), reference => Reverse(credit.Id, reference), account);

        Assert.That(ReversingLog.Entries.Skip(1).Select(entry => (entry.Level, entry.Message.Split(": ")[1])), Is.EqualTo(new[]
        {
            (LogLevel.Information, "unknownPosting."), (LogLevel.Information, "isAReversal."), (LogLevel.Information, "alreadyReversed."),
        }));
    }

    [Test]
    public async Task A_reversal_that_is_asked_for_again_is_told_the_one_that_exists_and_moves_nothing()
    {
        await OnTheSharedDatabase();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var (first, second) = (await Posted(Credit(account, NzdOf(1m), cash)), await Posted(Credit(account, NzdOf(2m), cash)));
        var reversal = await Posted(Reverse(first.Id, reference));

        Assert.That(await Reverse(first.Id, reference), Is.EqualTo(Again(reversal)));
        Assert.That(await Reverse(second.Id, reference), Is.EqualTo(Used(reversal)), "another posting to reverse");
        Assert.That(await Reverse(second.Id, first.Reference), Is.EqualTo(Used(first)), "the reference of a credit");

        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(2m), 3)));
        Assert.That(ReversingLog.Entries.Skip(1).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Warning, $"Refused the reversal {reference}: referenceUsed."), (LogLevel.Warning, $"Refused the reversal {first.Reference}: referenceUsed."),
        }));
    }

    [Test]
    public async Task While_the_core_takes_no_business_a_repeat_is_answered_and_a_new_reversal_is_to_be_tried_again_later()
    {
        await InFastForward();
        var (cash, account, reference) = (await Cash(), await NewAccount(), NewReference());
        var (first, second) = (await Posted(Credit(account, NzdOf(1m), cash)), await Posted(Credit(account, NzdOf(2m), cash)));
        var reversal = await Posted(Reverse(first.Id, reference));
        await StartAlone();

        Assert.That(await Reverse(second.Id), Is.EqualTo(new AccountPostingOutcome.TryAgainLater()));
        Assert.That(await Reverse(first.Id, reference), Is.EqualTo(Again(reversal)));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(2m), 3)));
        Assert.That(ReversingLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_two_reversals_at_once_of_one_credit_one_is_posted_and_the_other_refused()
    {
        await OnTheSharedDatabase();
        var account = await NewAccount();
        var credit = await Posted(Credit(account, NzdOf(1m), await Cash()));

        var outcomes = await AtOnce(account, Ask, Ask);

        var reversal = (await Postings.Read(credit.Id, CancellationToken.None))!.ReversedBy!;
        Assert.That(outcomes, Is.EquivalentTo(new[] { new AccountPostingOutcome.Posted(reversal, Today, Today), RefusedByTheLedger(new RefusalReason.AlreadyReversed(reversal)) }));
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(0m), 2)), "it moved once");

        Task<AccountPostingOutcome> Ask() => Reverse(credit.Id, lockTimeout: Patient);
    }

    [Test]
    public async Task A_posting_that_is_recorded_while_its_reversal_is_under_way_is_unknown_to_that_reversal()
    {
        await InFastForward();
        var (cash, deposits) = (await Cash(), await Deposits());
        var account = await NewAccount(deposits);
        var credit = await Posted(Credit(account, NzdOf(1m), cash));
        var (id, next) = (await IdOf(account), PostingId.Of(credit.Id.Value + 1));
        Task<AccountPostingOutcome> reversing;
        PostingId written;

        // The reversal has read that no posting has the id, and waits where it reads the accounts that the posting names.
        await using (var held = await HeldTable.Take(Database, "core.Account"))
        {
            reversing = Reverse(next, lockTimeout: Patient);
            await held.UntilOneWaits(reversing);
            written = await Database.WritePosting(
                First, PostingLine.Of(cash, Side.Debit, NzdOf(5m)), PostingLine.Of(deposits, Side.Credit, NzdOf(5m), id, LineNumber.Of(2)));
        }

        Assert.That(written, Is.EqualTo(next));
        Assert.That(async () => await reversing, Throws.Nothing);
        Assert.That(await reversing, Is.EqualTo(RefusedByTheLedger(new RefusalReason.UnknownPosting())));
        Assert.That((await Postings.Read(written, CancellationToken.None))!.ReversedBy, Is.Null);
        Assert.That(await BalanceRow(account), Is.EqualTo(Holds(NzdOf(1m), 1)));
        await Database.RemovePosting(written);
    }

    [Test]
    public void A_reversal_is_given_no_date_no_kind_no_account_and_no_line_number()
    {
        var given = typeof(PostingReversing).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetParameters())
            .Select(parameter => parameter.ParameterType);

        Assert.That(given, Is.EqualTo(new[] { typeof(PostingReference), typeof(PostingId), typeof(Narrative), typeof(AskedBy), typeof(CancellationToken) }));
    }
}
