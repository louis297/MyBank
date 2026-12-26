using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R9, R11, R12, R14 and R15, CL7 R8, and PE1 R16, R17, R19 and R20: opening an account under a product.</summary>
public sealed class AccountOpeningTests : AccountsFixture
{
    [Test]
    public async Task An_account_is_opened_for_a_customer_under_a_product_and_nothing_is_booked()
    {
        await OnTheSharedDatabase();
        var (customer, deposits, inUsd) = (await Customer(), await Deposits(), await Deposits(Usd));
        var (savings, plain, dollars) = (await Savings(deposits), await Product(under: deposits), await Product(Usd, inUsd));
        var (first, second, third) = (NewRequest(), NewRequest(), NewRequest());

        var numbers = new[]
        {
            Number(await OpenAccount(first, new AccountContent(customer, savings))),
            Number(await OpenAccount(second, new AccountContent(customer, plain))),
            Number(await OpenAccount(third, new AccountContent(customer, dollars))),
        };

        var rows = await AccountRows(first, second, third);
        var row = rows[0];
        Assert.That(
            (row.AccountNumber, row.CustomerNumber, row.ProductCode, row.Currency, row.GlAccountNumber, row.OpenedOn),
            Is.EqualTo((numbers[0].Value, customer.Value, savings.Value, Nzd, deposits.Value, Today)));
        Assert.That((row.OpenedBy, row.OpenedAt, row.RequestId), Is.EqualTo(("local", Afternoon, first.Value)));
        Assert.That(row.AccountId, Is.GreaterThanOrEqualTo(1));
        Assert.That(rows.Select(its => its.RequestId), Is.EqualTo(new[] { first.Value, second.Value, third.Value }), "a later account has a higher account id");
        Assert.That(rows.Select(its => its.AccountNumber), Is.EqualTo(numbers.Select(number => number.Value)));
        Assert.That(numbers, Is.Unique);
        Assert.That(numbers.Where(number => !number.Equals(Rule.Read(number.Value)) || !number.Value.EndsWith("-000", StringComparison.Ordinal)), Is.Empty);
        Assert.That((rows[1].ProductCode, rows[1].Currency, rows[1].GlAccountNumber), Is.EqualTo((plain.Value, Nzd, deposits.Value)));
        Assert.That((rows[2].ProductCode, rows[2].Currency, rows[2].GlAccountNumber), Is.EqualTo((dollars.Value, Usd, inUsd.Value)));

        Assert.That(
            await Scalar(Database.Core, $"SELECT COUNT(*) FROM core.PostingLine AS line JOIN core.GlAccount AS its ON its.GlAccountId = line.GlAccountId WHERE its.GlAccountNumber = N'{deposits}'"),
            Is.Zero);
        var balances = new GlAccountBalances(LedgerStore.Contexts(Database.Core), Chart, new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock));
        Assert.That((await balances.AsTheBooksStand(deposits, CancellationToken.None) as GlAccountBalanceAnswer.Found)?.Balance, Is.EqualTo(Money.Zero(Nzd)));

        Assert.That(AccountLog.Entries, Has.Count.EqualTo(3));
        Assert.That((AccountLog.Entries[0].Level, AccountLog.Entries[0].Message), Is.EqualTo((
            LogLevel.Information, $"Opened the account {numbers[0]} of the customer {customer}, in NZD, under the product {savings}, for the request {first}, which local sent.")));
    }

    [Test]
    public async Task An_account_that_is_opened_has_a_balance_row_with_no_money_and_no_line()
    {
        await OnTheSharedDatabase();

        foreach (var (currency, text) in new[] { (Nzd, "0.00"), (Usd, "0.00"), (Jpy, "0") })
        {
            var number = Number(await OpenAccount(NewRequest(), new AccountContent(await Customer(), await Product(currency))));

            var balance = await BalanceRow(number);

            Assert.That(balance, Is.EqualTo(AccountBalance.Of(Money.Zero(currency), 0, Today)));
            Assert.That((balance!.Kept.ToString(), balance.OnHold.ToString(), balance.State, balance.Freeze), Is.EqualTo((text, text, AccountState.Open, (AccountFreezeInPlace?)null)));
        }
    }

    [Test]
    public async Task Only_an_opening_that_opened_an_account_writes_a_balance_row()
    {
        await InFastForward();
        var (request, content) = (NewRequest(), await Content());
        await OpenAccount(request, content);
        Assert.That(await BalanceRows(), Is.EqualTo(1));

        await OpenAccount(request, content);
        await OpenAccount(NewRequest(), content with { Product = ProductsFixtures.ProductCode() });

        Assert.That(await BalanceRows(), Is.EqualTo(1));
    }

    [Test]
    public async Task The_same_request_again_is_told_the_number_that_the_first_was_given()
    {
        await OnTheSharedDatabase();
        var (request, content) = (NewRequest(), await Content());
        var number = Number(await OpenAccount(request, content));
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await OpenAccount(request, content), Is.EqualTo(new OpenAccountOutcome.AlreadyOpened(number)));
        Assert.That(await OpenAccount(request, content, "another"), Is.EqualTo(new OpenAccountOutcome.AlreadyOpened(number)), "who asks is not content");

        var row = (await AccountRows(request)).Single();
        Assert.That((row.OpenedBy, row.OpenedAt), Is.EqualTo(("local", Afternoon)));
        Assert.That(AccountLog.Entries, Has.Count.EqualTo(1), "a repeat logs nothing");
    }

    [Test]
    public async Task A_request_id_with_other_content_is_reused_and_nothing_is_written()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var (request, content) = (NewRequest(), new AccountContent(await Customer(), await Savings(deposits)));
        await OpenAccount(request, content);

        foreach (var other in new[]
        {
            content with { Customer = await Customer(Kauri) },
            content with { Product = await Savings(deposits) },
            content with { Product = await Product(Usd) },
        })
        {
            Assert.That(await OpenAccount(request, other, "another"), Is.EqualTo(new OpenAccountOutcome.RequestIdReused()), $"{other}");
        }

        Assert.That((await AccountRows(request)).Single().Content(), Is.EqualTo(content));
        Assert.That(AccountLog.Entries.Skip(1).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(Enumerable.Repeat(
            (LogLevel.Warning, $"another sent the request id {request} again, to open an account. It opened one with other content."), 3)));
    }

    [Test]
    public async Task What_the_bank_has_no_such_account_of_is_refused_with_its_reason_and_uses_nothing_up()
    {
        await InFastForward();
        var content = await Content();
        var (nobody, none) = (CustomerNumber.Of("C100002"), ProductsFixtures.ProductCode());

        foreach (var (asked, reason, word) in new (AccountContent, OpeningRefusal, string)[]
        {
            (content with { Customer = nobody }, new OpeningRefusal.UnknownCustomer(), "unknownCustomer"),
            (new AccountContent(nobody, none), new OpeningRefusal.UnknownCustomer(), "unknownCustomer"),
            (content with { Product = none }, new OpeningRefusal.UnknownProduct(), "unknownProduct"),
        })
        {
            var (request, before) = (NewRequest(), AccountLog.Entries.Count);

            Assert.That(await OpenAccount(request, asked), Is.EqualTo(new OpenAccountOutcome.Refused(reason)), $"{asked}");

            Assert.That(reason.Word, Is.EqualTo(word));
            Assert.That(await AccountRows(request), Is.Empty);
            Assert.That(await Count(NumberSeries.Account), Is.Zero);
            Assert.That(AccountLog.Entries.Skip(before).Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
            {
                (LogLevel.Information, $"Refused to open an account for the request {request}: {word}."),
            }));
        }
    }

    [Test]
    public async Task A_request_that_was_refused_is_opened_once_what_was_wrong_is_put_right()
    {
        await InFastForward();
        var (request, content) = (NewRequest(), new AccountContent(CustomerNumber.Of("C100001"), await Product()));
        Assert.That(await OpenAccount(request, content), Is.EqualTo(new OpenAccountOutcome.Refused(new OpeningRefusal.UnknownCustomer())));

        Assert.That(await Customer(), Is.EqualTo(content.Customer));

        Assert.That(await OpenAccount(request, content), Is.EqualTo(Opened("99-0001-0500007-000")));
    }

    [Test]
    public async Task The_first_accounts_of_a_core_have_the_first_numbers_of_the_rule()
    {
        await InFastForward();
        var content = await Content();

        foreach (var (number, taken) in new[]
        {
            ("99-0001-0500007-000", 1), ("99-0001-0500015-000", 2), ("99-0001-0500023-000", 3), ("99-0001-0500031-000", 4), ("99-0001-0500058-000", 6),
        })
        {
            Assert.That(await OpenAccount(NewRequest(), content), Is.EqualTo(Opened(number)));
            Assert.That(await Count(NumberSeries.Account), Is.EqualTo(taken));
        }
    }

    [Test]
    public async Task Of_two_at_once_with_one_request_id_one_opens_the_account_and_the_other_is_told_its_number()
    {
        await InFastForward();
        var (request, content) = (NewRequest(), await Content());

        var outcomes = await AtOnce(NumberSeries.Account, () => OpenAccount(request, content, lockTimeout: Patient), () => OpenAccount(request, content, "another", Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened("99-0001-0500007-000"), new OpenAccountOutcome.AlreadyOpened(AccountNumber.Of("99-0001-0500007-000")) }));
        Assert.That(await AccountRows(request), Has.Count.EqualTo(1));
        Assert.That(await BalanceRows(), Is.EqualTo(1));
        Assert.That(await Count(NumberSeries.Account), Is.EqualTo(1));
        Assert.That(AccountLog.Entries, Has.Count.EqualTo(1), "the one that was run once more logged nothing");
    }

    [Test]
    public async Task Two_at_once_with_two_request_ids_get_two_numbers()
    {
        await InFastForward();
        var (one, other, content) = (NewRequest(), NewRequest(), await Content());

        var outcomes = await AtOnce(NumberSeries.Account, () => OpenAccount(one, content, lockTimeout: Patient), () => OpenAccount(other, content, lockTimeout: Patient));

        Assert.That(outcomes, Is.EquivalentTo(new[] { Opened("99-0001-0500007-000"), Opened("99-0001-0500015-000") }));
        Assert.That(await AccountRows(one, other), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_opening_waits_for_the_row_of_its_series_and_for_no_other()
    {
        await InFastForward();
        var content = await Content();
        Task<OpenAccountOutcome> opening;
        await using (var held = await HeldSeries.Take(Database, "account"))
        {
            opening = OpenAccount(NewRequest(), content, lockTimeout: Patient);
            await held.UntilWaiting(1);

            Assert.That(await OpenCustomer(NewRequest(), Kauri), Is.InstanceOf<OpenCustomerOutcome.Opened>(), "the other series is free");

            Assert.That((opening.IsCompleted, await held.Waiting()), Is.EqualTo((false, 1)));
        }

        Assert.That(await opening, Is.EqualTo(Opened("99-0001-0500007-000")));
    }

    /// <summary>PE1 R19: the row of the product is held as a change of its rates holds it.</summary>
    [Test]
    public async Task An_opening_does_not_wait_for_the_row_of_its_product()
    {
        await InFastForward();
        var content = await Content();
        await using var held = await HeldProduct.Take(Database, content.Product);

        Assert.That(await OpenAccount(NewRequest(), content, lockTimeout: Brief), Is.EqualTo(Opened("99-0001-0500007-000")));
    }

    /// <summary>The table that is held is the one that an opening writes last, so the first run has written its account when it loses the lock.</summary>
    [Test]
    public async Task An_opening_that_lost_a_lock_once_is_run_once_more_and_opens_and_logs_once()
    {
        await InFastForward();
        var (request, content) = (NewRequest(), await Content());
        await using var held = await HeldForOneRun.Take(Database, "core.AccountBalance", Clock);

        Assert.That(await OpenAccount(request, content, lockTimeout: Brief, time: held), Is.EqualTo(Opened("99-0001-0500007-000")));

        Assert.That(held.Reads, Is.EqualTo(2), "the first run lost the lock, and the second did not");
        Assert.That(await AccountRows(request), Has.Count.EqualTo(1));
        Assert.That(await BalanceRows(), Is.EqualTo(1));
        Assert.That(await Count(NumberSeries.Account), Is.EqualTo(1), "the first run used up no number");
        Assert.That(AccountLog.Entries, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task While_the_core_is_not_taking_business_none_is_opened_and_a_repeat_is_answered()
    {
        await InFastForward();
        var (before, during, content) = (NewRequest(), NewRequest(), await Content());
        var number = Number(await OpenAccount(before, content));
        await StartAlone();

        Assert.That(await OpenAccount(during, content), Is.EqualTo(new OpenAccountOutcome.TryAgainLater()));
        Assert.That(await OpenAccount(during, content with { Customer = CustomerNumber.Of("C100009") }), Is.EqualTo(new OpenAccountOutcome.TryAgainLater()), "nothing is refused either");
        Assert.That(await OpenAccount(before, content), Is.EqualTo(new OpenAccountOutcome.AlreadyOpened(number)));

        Assert.That(await AccountRows(during), Is.Empty);
        Assert.That(await Count(NumberSeries.Account), Is.EqualTo(1));
    }

    [Test]
    public async Task When_the_rule_has_no_serial_left_an_opening_is_refused_and_uses_nothing_up()
    {
        await InFastForward();
        Rule = new NewZealandAccountNumberRule("99", "0001", 50_003, 50_004);
        var (next, content) = (NewRequest(), await Content());
        var refused = new OpenAccountOutcome.Refused(new OpeningRefusal.NoAccountNumberLeft());

        Assert.That(await OpenAccount(NewRequest(), content), Is.EqualTo(Opened("99-0001-0500031-000")));
        Assert.That(await OpenAccount(next, content), Is.EqualTo(refused));

        Assert.That(refused.Reason.Word, Is.EqualTo("noAccountNumberLeft"));
        Assert.That(await AccountRows(next), Is.Empty);
        Assert.That(await Count(NumberSeries.Account), Is.EqualTo(1));
    }

    [Test]
    public async Task With_another_rule_the_numbers_are_of_its_form()
    {
        await InFastForward();
        Rule = new AnotherRule();
        var (first, second, content) = (NewRequest(), NewRequest(), await Content());

        Assert.That(await OpenAccount(first, content), Is.EqualTo(Opened("T00000001")));
        Assert.That(await OpenAccount(second, content), Is.EqualTo(Opened("T00000003")));

        Assert.That((await AccountRows(first, second)).Select(row => row.AccountNumber), Is.EqualTo(new[] { "T00000001", "T00000003" }));
        Assert.That(await Count(NumberSeries.Account), Is.EqualTo(3));
        Assert.That(await OpenAccount(first, content), Is.EqualTo(new OpenAccountOutcome.AlreadyOpened(AccountNumber.Of("T00000001"))));
        Assert.That(Rule.Read("99-0001-0500007-000"), Is.Null);
    }

    private static OpenAccountOutcome Opened(string number) => new OpenAccountOutcome.Opened(AccountNumber.Of(number));

    private static AccountNumber Number(OpenAccountOutcome outcome)
    {
        Assert.That(outcome, Is.InstanceOf<OpenAccountOutcome.Opened>());
        return ((OpenAccountOutcome.Opened)outcome).Number;
    }
}
