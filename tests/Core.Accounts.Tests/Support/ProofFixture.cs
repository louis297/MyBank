using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Primitives;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// What the tests of the two proofs share (CL6). A proof is of a whole database, so each test has one of its own, with a chart that has
/// numbers in an order. A test that needs books which differ writes the wrong row itself, as the owner login.
/// </summary>
public abstract class ProofFixture : RestraintFixture
{
    protected static readonly GlAccountNumber Cash1 = GlAccountNumber.Of("1010-NZD");
    protected static readonly GlAccountNumber Deposits1 = GlAccountNumber.Of("2010-NZD");
    protected static readonly GlAccountNumber Capital1 = GlAccountNumber.Of("3010-NZD");

    /// <summary>A core in fast-forward with cash, deposits and capital in NZD.</summary>
    protected async Task ACore(params Currency[] others)
    {
        await InFastForward(others);
        await Open(Capital1, GlAccountType.Equity);
        await Open(Deposits1, GlAccountType.Liability, hasSubledger: true);
        await Open(Cash1, GlAccountType.Asset);
    }

    protected async Task Open(GlAccountNumber number, GlAccountType type, Currency? currency = null, bool hasSubledger = false) =>
        Assert.That(
            await new GlAccountOpening(Transactions(), Taking, Clock, NullLogger<GlAccountOpening>.Instance).Open(
                number, new GlAccountContent(GlAccountName.Of($"{type} of the test"), type, currency ?? Nzd, hasSubledger), AskedBy.Of("local"), CancellationToken.None),
            Is.InstanceOf<OpenGlAccountOutcome.Opened>());

    /// <summary>Opens an account under deposits, credited with so much from cash.</summary>
    protected Task<AccountNumber> AccountWith(decimal amount) => AccountWith(NzdOf(amount), Deposits1, Cash1);

    protected SubledgerComparing Comparing(TimeSpan? lockTimeout = null) => new(Transactions(lockTimeout), new TrialBalanceReading(Transactions(lockTimeout)), new AccountTotalsReading());

    protected Task<SubledgerComparison> Compare(TimeSpan? lockTimeout = null) => Comparing(lockTimeout).Compare(CancellationToken.None);

    protected ProofRunMeter Meter { get; } = new();

    protected ListLogger<BooksProving> ProvingLog { get; } = new();

    [TearDown]
    public void NothingListens() => Meter.Dispose();

    /// <summary>Proves the books, as <c>local</c>, under a new request id unless one is given.</summary>
    protected Task<ProveBooksOutcome> Prove(RequestId? request = null, string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new BooksProving(
            Transactions(lockTimeout), new TrialBalanceReading(Transactions(lockTimeout)), Comparing(lockTimeout), Taking, time ?? Clock, Meter.Factory, ProvingLog)
            .Prove(request ?? NewRequest(), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Holds that a proof run was recorded, and gives it.</summary>
    protected static async Task<ProofRun> Recorded(Task<ProveBooksOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<ProveBooksOutcome.Recorded>());
        return ((ProveBooksOutcome.Recorded)outcome).Run;
    }

    protected LastProofRunReading LastProofRun => new(AccountsStore.Contexts(Database.Core));

    /// <summary>The rows of the proof runs, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<ProofRunRecord>> ProofRuns()
    {
        await using var context = Context();
        return await context.ProofRuns.AsNoTracking().OrderBy(row => row.ProofRunId).ToListAsync();
    }

    /// <summary>1,000.00 is paid in, from capital to cash.</summary>
    protected Task PaidIn() => GlPosting(Capital1, Cash1, NzdOf(1000m));

    /// <summary>Each GL account of a comparison as one line of text.</summary>
    protected static IReadOnlyList<string> GlText(SubledgerComparison comparison) =>
    [
        .. comparison.GlAccounts.Select(its =>
            $"{its.GlAccount}: {its.Accounts} accounts, {its.KeptBalances} - {its.GlBalance} = {its.Difference} {its.Currency.Code}{(its.Agrees ? "" : ", differs")}"),
    ];

    /// <summary>Writes a row past the code, as the owner login.</summary>
    protected async Task Write(string statement)
    {
        WroteWrongRows = true;
        await Scalar(Database.Owner, statement);
    }

    /// <summary>Changes the balance row of an account past the code.</summary>
    protected async Task WriteBalance(AccountNumber account, string set) => await Write($"UPDATE core.AccountBalance SET {set} WHERE AccountId = {await Key(account)}");

    /// <summary>Holds that the comparison finds nothing: no GL account and no account differs.</summary>
    protected async Task TheBooksAgree()
    {
        var comparison = await Compare();
        Assert.That((comparison.Agrees, comparison.DifferingAccounts, comparison.Accounts.Count), Is.EqualTo((true, 0, 0)), string.Join("; ", GlText(comparison)));
    }
}
