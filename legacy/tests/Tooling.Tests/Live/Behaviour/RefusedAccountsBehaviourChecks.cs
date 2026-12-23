using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R70 to R72: an account that Fineract does not have, a closed account, and a blocked one.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class RefusedAccountsBehaviourChecks : BehaviourChecks
{
    private const string NotFound = "error.msg.resource.not.found";
    private const string RuleBroken = "validation.msg.domain.rule.violation";
    private const string NoSuchAccount = "error.msg.saving.account.id.invalid";
    private const string NotActive = "error.msg.savingsaccount.transaction.account.is.not.active";
    private const string Blocked = "error.msg.saving.account.blocked.transaction.not.allowed";
    private const string DebitsBlocked = "error.msg.savings.account.debit.transaction.not.allowed";
    private const string CreditsBlocked = "error.msg.savings.account.credit.transaction.not.allowed";

    // ---- R70 ----

    [Test]
    public async Task R70_an_account_that_Fineract_does_not_have_is_refused_404_in_a_read_in_a_read_through_it_and_in_a_write()
    {
        var none = new CheckAccount("CHK-A-" + Draw(), 0, 0, "none");

        var refusals = new[]
        {
            await Client.Send(HttpMethod.Get, none.Path),
            await Client.Send(HttpMethod.Get, $"{none.Path}/transactions/external-id/{NewTransactionId()}"),
            await TryDeposit(none, 1.00m),
            await TryWithdraw(none, 1.00m),
        };

        foreach (var refusal in refusals)
        {
            AssertRefused(refusal, 404, NotFound, NoSuchAccount);
        }
    }

    // ---- R71 ----

    [Test]
    public async Task R71_a_closed_account_takes_no_deposit_and_no_withdrawal_and_is_still_read_with_its_transactions()
    {
        var account = await OpenAccount("CNZD");
        var reference = NewTransactionId();
        var id = await Deposit(account, 100.00m, externalId: reference);
        await Close(account);
        var before = await Listed(account);

        var deposit = await TryDeposit(account, 10.00m, Today);
        var withdrawal = await TryWithdraw(account, 10.00m, Today);

        AssertInvalid(deposit, NotActive);
        AssertInvalid(withdrawal, NotActive);
        Assert.That(await Listed(account), Is.EqualTo(before));
        var read = await Get(account.Path);
        Assert.That((Flag(read, "status", "closed"), Flag(read, "status", "active"), Figure(Summary(read), "accountBalance")), Is.EqualTo((true, false, 0m)));
        var booked = Tx.Read(await Get($"{account.Path}/transactions/external-id/{reference}"));
        Assert.That((booked.Id, booked.Amount, booked.Reversed), Is.EqualTo((id, 100.00m, false)));
    }

    // ---- R72 ----

    [Test]
    public async Task R72_a_blocked_account_takes_no_deposit_and_no_withdrawal_until_the_block_is_taken_off()
    {
        var account = await AccountWithAHundred();

        await Block(account, "block");
        AssertRefused(await TryDeposit(account, 10.00m, Today), 403, RuleBroken, Blocked);
        AssertRefused(await TryWithdraw(account, 10.00m, Today), 403, RuleBroken, Blocked);
        await AssertBlocks(account, all: true, debits: false, credits: false);
        Assert.That(await Balance(account), Is.EqualTo(100.00m));

        await AccountCommand(account, "unblock");
        await Deposit(account, 10.00m, Today);
        await Withdraw(account, 20.00m, Today);
        await AssertBlocks(account, all: false, debits: false, credits: false);
        Assert.That(await Balance(account), Is.EqualTo(90.00m));
    }

    [Test]
    public async Task R72_an_account_that_is_blocked_for_debits_takes_a_deposit_and_no_withdrawal()
    {
        var account = await AccountWithAHundred();

        await Block(account, "blockDebit");
        AssertRefused(await TryWithdraw(account, 10.00m, Today), 403, RuleBroken, DebitsBlocked);
        await Deposit(account, 10.00m, Today);
        await AssertBlocks(account, all: false, debits: true, credits: false);

        await AccountCommand(account, "unblockDebit");
        await Withdraw(account, 20.00m, Today);
        await AssertBlocks(account, all: false, debits: false, credits: false);
        Assert.That(await Balance(account), Is.EqualTo(90.00m));
    }

    [Test]
    public async Task R72_an_account_that_is_blocked_for_credits_takes_a_withdrawal_and_no_deposit()
    {
        var account = await AccountWithAHundred();

        await Block(account, "blockCredit");
        AssertRefused(await TryDeposit(account, 10.00m, Today), 403, RuleBroken, CreditsBlocked);
        await Withdraw(account, 10.00m, Today);
        await AssertBlocks(account, all: false, debits: false, credits: true);

        await AccountCommand(account, "unblockCredit");
        await Deposit(account, 20.00m, Today);
        await AssertBlocks(account, all: false, debits: false, credits: false);
        Assert.That(await Balance(account), Is.EqualTo(110.00m));
    }

    private async Task<CheckAccount> AccountWithAHundred()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 100.00m);
        return account;
    }

    /// <summary>Closes the account on the business date. Fineract takes the balance off it first.</summary>
    private Task<JsonElement> Close(CheckAccount account) => Write($"{account.Path}?command=close", new JsonObject
    {
        ["closedOnDate"] = Text(Today),
        ["withdrawBalance"] = true,
        ["paymentTypeId"] = PaymentType,
        ["dateFormat"] = DateFormat,
        ["locale"] = "en",
    });

    /// <summary>Sends <c>block</c>, <c>blockDebit</c> or <c>blockCredit</c>, each of which must have a reason.</summary>
    private Task<JsonElement> Block(CheckAccount account, string command) =>
        Write($"{account.Path}?command={command}", new JsonObject { ["reasonForBlock"] = "Check" });

    private async Task AssertBlocks(CheckAccount account, bool all, bool debits, bool credits)
    {
        var read = await Get(account.Path);
        Assert.That(
            (Flag(read, "status", "active"), Flag(read, "subStatus", "block"), Flag(read, "subStatus", "blockDebit"), Flag(read, "subStatus", "blockCredit")),
            Is.EqualTo((true, all, debits, credits)));
    }

    private static bool Flag(JsonElement account, string status, string name) => account.GetProperty(status).GetProperty(name).GetBoolean();
}
