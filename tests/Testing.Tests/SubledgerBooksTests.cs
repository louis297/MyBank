using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>
/// CL7 R24, CL4 R16, CL5 R25, PE5 R21 and MG3 R34: the check finds each way in which the subledger is not whole. The tests write the postings and move the balance rows
/// themselves, as the owner login, into a database of their own: the use cases would write none of the wrong ones.
/// </summary>
[Parallelizable(ParallelScope.Children)]
public sealed class SubledgerBooksTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    private const string Paid = "100: cash > deposits first 1";

    /// <summary>
    /// Each posting is its amount, and the posting that it reverses if it does, by its number; and then its two lines, each as its GL
    /// account and the account and the line number if it names one. The first is a debit before a &gt; and a credit before a &lt;. Each
    /// balance is the account, its kept balance and its last line number, or that it has none. The accounts first, second, spent and idle
    /// stand under deposits, and dollars under deposits-usd. What is expected is every line that the check gives.
    /// </summary>
    private static IEnumerable<TestCaseData> Books()
    {
        yield return Case(
            "Whole books",
            [Paid, "30: deposits first 2 > cash", "20: deposits first 3 > deposits second 1", "80: cash > deposits spent 1", "80: deposits spent 2 > cash", "80 4: cash < deposits spent 3", "5: cash-usd > deposits-usd dollars 1"],
            ["first 50 3", "second 20 1", "spent -80 3", "dollars 5 1"]);
        yield return Case("An account with no balance row", [], ["first none"], "the account {first}: it has no balance row.");
        yield return Case(
            "A line of an account that nobody opened",
            ["100: cash > deposits 7001 1"],
            [],
            "the account with the id 7001: 1 lines name it, and there is no such account.",
            "the GL account {deposits}: its balance is 100, and the kept balances under it add up to 0.");
        yield return Case(
            "A line against another liability than its account stands under",
            ["100: cash > savings first 1"],
            ["first 100 1"],
            "the account {first}: its line 1 is against the GL account {savings}, and it stands under {deposits}.",
            "the GL account {deposits}: its balance is 0, and the kept balances under it add up to 100.",
            "the GL account {savings}: its balance is 100, and the kept balances under it add up to 0.");
        yield return Case(
            "Lines with a line number left out",
            ["60: cash > deposits first 1", "40: cash > deposits first 3"],
            ["first 100 2"],
            "the account {first}: its line numbers are 1, 3.");
        yield return Case(
            "A last line number that is not the number of the lines",
            [Paid, "10: cash > deposits first 2"],
            ["first 110 3"],
            "the account {first}: its last line number is 3, and 2 lines name it.");
        yield return Case(
            "A kept balance that is not the sum of the lines",
            [Paid],
            ["first 100.01 1"],
            "the account {first}: its kept balance is 100.01, and its lines add up to 100.",
            "the GL account {deposits}: its balance is 100, and the kept balances under it add up to 100.01.");
    }

    private static TestCaseData Case(string name, string[] postings, string[] balances, params string[] expected) => new TestCaseData(postings, balances, expected).SetName(name);

    [TestCaseSource(nameof(Books))]
    public async Task The_check_names_the_account_or_the_GL_account_that_is_wrong(string[] postings, string[] balances, string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        var names = new Dictionary<string, string>
        {
            ["cash"] = (await database.OpenGlAccount(GlAccountType.Asset, Nzd)).Value,
            ["cash-usd"] = (await database.OpenGlAccount(GlAccountType.Asset, Usd)).Value,
            ["savings"] = (await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true)).Value,
        };
        var (deposits, inUsd) = (await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true), await database.OpenGlAccount(GlAccountType.Liability, Usd, hasSubledger: true));
        (names["deposits"], names["deposits-usd"]) = (deposits.Value, inUsd.Value);
        foreach (var account in new[] { "first", "second", "spent", "idle" })
        {
            names[account] = (await database.OpenAccount(Nzd, under: deposits)).Value;
        }

        names["dollars"] = (await database.OpenAccount(Usd, under: inUsd)).Value;
        for (var n = 0; n < postings.Length; n++)
        {
            await Write(database, names, $"P-{n + 1}", postings[n]);
        }

        foreach (var balance in balances.Select(balance => balance.Split(' ')))
        {
            var its = $"WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = N'{names[balance[0]]}')";
            await Sql.Scalar(
                database.Owner,
                balance[1] == "none" ? $"DELETE FROM core.AccountBalance {its}" : $"UPDATE core.AccountBalance SET KeptBalance = {balance[1]}, LastLineNumber = {balance[2]} {its}");
        }

        var problems = await SubledgerBooks.Problems(database);

        Assert.That(problems, Is.EquivalentTo(expected.Select(line => names.Aggregate(line, (text, name) => text.Replace($"{{{name.Key}}}", name.Value, StringComparison.Ordinal)))));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "the check of the ledger sees nothing of it");
    }

    [TestCase("2027-03-01", "the account {0}: its line 1 counts from 2027-03-01, and it was opened on 2027-03-02.")]
    [TestCase("2027-03-02")]
    public async Task A_line_that_counts_from_a_day_before_its_account_was_opened_is_found(string valueDate, params string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        await database.MoveTheBusinessDateOn(1);
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var account = (await database.OpenAccount(Nzd, under: deposits)).Value;
        var names = new Dictionary<string, string> { ["cash"] = cash.Value, ["deposits"] = deposits.Value, ["first"] = account };

        await Write(database, names, "P-1", Paid, bookingDate: "2027-03-02", valueDate);
        await Sql.Scalar(database.Owner, "UPDATE core.AccountBalance SET KeptBalance = 100, LastLineNumber = 1");

        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(expected.Select(line => line.Replace("{0}", account, StringComparison.Ordinal))));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "the check of the ledger sees nothing of it");
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    /// <summary>
    /// What an account is said to be, and what is wrong with it, by statements that the test runs as the owner login; what the check gives;
    /// and what puts it right again. The ids are those of a fresh database, from 1.
    /// </summary>
    private static IEnumerable<TestCaseData> WhatAnAccountIs()
    {
        yield return Wrong(
            "An amount on hold that is not the sum of the holds",
            [Hold(20m), Now("AmountOnHold = 30")],
            "its amount on hold is 30, and its holds in place add up to 20.",
            [Now("AmountOnHold = 20")]);
        yield return Wrong(
            "An amount on hold that still counts a hold which was released",
            [Hold(20m), Hold(10m), Release(1), Now("AmountOnHold = 30")],
            "its amount on hold is 30, and its holds in place add up to 10.",
            [Now("AmountOnHold = 10")]);
        yield return Wrong(
            "Two account freezes in place",
            [Freeze(), Freeze(), Now("AccountFreezeId = 2, FreezeBlocks = N'debits'")],
            "it has the account freezes 1 and 2 in place.",
            [Lift(1)]);
        yield return Wrong(
            "An account freeze in place that the balance row does not name",
            [Freeze()],
            "its balance row names no account freeze, and the account freeze 1 is in place.",
            [Now("AccountFreezeId = 1, FreezeBlocks = N'debits'")]);
        yield return Wrong(
            "A balance row that names an account freeze which was lifted",
            [Freeze(), Lift(1), Now("AccountFreezeId = 1, FreezeBlocks = N'debits'")],
            "its balance row names the account freeze 1, which is not in place.",
            [Now("AccountFreezeId = NULL, FreezeBlocks = NULL")]);
        yield return Wrong(
            "A state that no change of state made", [Now("AccountState = N'dormant'")], "its state is dormant, and its changes of state left it open.", [Change("open", "dormant")]);
        yield return Wrong(
            "A state that is not where the last change went",
            [Change("open", "dormant")],
            "its state is open, and its changes of state left it dormant.",
            [Now("AccountState = N'dormant'")]);
        yield return Wrong(
            "A change of state that does not begin where the one before it ended",
            [Change("open", "dormant"), Change("open", "closed"), Now("AccountState = N'closed'")],
            "its change of state 2 begins at open, and the account was dormant.",
            ["UPDATE core.AccountStateChange SET FromState = N'dormant' WHERE AccountStateChangeId = 2"]);
        yield return Wrong(
            "A first change of state that does not begin at open",
            [Change("dormant", "closed"), Now("AccountState = N'closed'")],
            "its change of state 1 begins at dormant, and the account was open.",
            ["UPDATE core.AccountStateChange SET FromState = N'open'"]);
        yield return Wrong(
            "A hold that was released before it was placed",
            [Hold(20m, day: 2), Release(1, day: 1)],
            "its hold 1 was released on 2027-03-01, and placed on 2027-03-02.",
            ["UPDATE core.HoldRelease SET ReleasedOn = '2027-03-02'"]);
        yield return Wrong(
            "An account freeze that was lifted before it was placed",
            [Freeze(day: 2), Lift(1, day: 1)],
            "its account freeze 1 was lifted on 2027-03-01, and placed on 2027-03-02.",
            ["UPDATE core.AccountFreezeLift SET LiftedOn = '2027-03-02'"]);
    }

    private static TestCaseData Wrong(string name, string[] statements, string expected, string[] putRight) => new TestCaseData(statements, expected, putRight).SetName(name);

    [TestCaseSource(nameof(WhatAnAccountIs))]
    public async Task The_check_names_an_account_whose_balance_row_and_records_differ(string[] statements, string expected, string[] putRight)
    {
        await using var database = await OfTwoCurrencies();
        var account = (await database.OpenAccount(Nzd)).Value;

        await Run(database, account, statements);

        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(new[] { $"the account {account}: {expected}" }));

        await Run(database, account, putRight);

        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_line_that_was_booked_after_the_closing_of_its_account_is_found()
    {
        await using var database = await OfTwoCurrencies();
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var account = (await database.OpenAccount(Nzd, under: deposits)).Value;
        var names = new Dictionary<string, string> { ["cash"] = cash.Value, ["deposits"] = deposits.Value, ["first"] = account };
        await Write(database, names, "P-1", Paid);
        await Write(database, names, "P-2", "100: deposits first 2 > cash", bookingDate: "2027-03-03");
        await Run(database, account, Now("LastLineNumber = 2, AccountState = N'closed', UnusedSince = '2027-03-03'"), Change("open", "closed", day: 2));

        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(new[] { $"the account {account}: its line 2 was booked on 2027-03-03, and it was closed on 2027-03-02." }));

        await Run(database, account, "UPDATE core.Posting SET BookingDate = '2027-03-02' WHERE PostingReference = N'P-2'", Now("UnusedSince = '2027-03-02'"));

        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task Holds_freezes_and_states_that_agree_with_the_balance_rows_are_whole()
    {
        await using var database = await OfTwoCurrencies();
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var accounts = new List<string>();
        for (var n = 0; n < 5; n++)
        {
            accounts.Add((await database.OpenAccount(Nzd, under: deposits)).Value);
        }

        await Run(database, accounts[0], Hold(20m), Hold(5m), Hold(10m, day: 2), Release(2, day: 3), Now("AmountOnHold = 30"));
        await Run(database, accounts[1], Freeze(), Lift(1), Freeze("allActivity", day: 2), Now("AccountFreezeId = 2, FreezeBlocks = N'allActivity'"));
        await Run(database, accounts[2], Change("open", "dormant"), Change("dormant", "open"));
        await Run(database, accounts[3], Change("open", "closed"), Now("AccountState = N'closed'"));
        await Write(database, new Dictionary<string, string> { ["cash"] = cash.Value, ["deposits"] = deposits.Value, ["first"] = accounts[4] }, "P-1", Paid);
        await Run(database, accounts[4], Hold(150m), Now("KeptBalance = 100, LastLineNumber = 1, AmountOnHold = 150"));

        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>
    /// The dormancy of an account, by statements that the test runs as the owner login, and every line that the check gives (PE5 R21). The account was
    /// opened on 2027-03-01 under a product with a dormancy period of 3, and nobody has used it: its dormancy date is 2027-03-04. The ledger alone has
    /// closed the dates up to 2027-03-09, so no step has begun for one but by a statement of the test.
    /// </summary>
    private static IEnumerable<TestCaseData> Dormancy()
    {
        yield return Dormant(
            "Made dormant by EOD, open again by an operator, and made dormant by EOD again",
            [EodChange(4, since: 1), DormancyStep(4), Change("dormant", "open", day: 6), DormancyStep(6), EodChange(9, since: 6), DormancyStep(9), Now("AccountState = N'dormant', UnusedSince = '2027-03-06'")]);
        yield return Dormant("Due on a date that closed with no dormancy step", [DormancyStep(3)]);
        yield return Dormant(
            "Made dormant on a later date than its dormancy date, as after one with no step", [EodChange(5, since: 1), DormancyStep(5), Now("AccountState = N'dormant'")]);
        yield return Dormant(
            "Made dormant and closed by an operator, whether or not it is due",
            [Change("open", "dormant", day: 2), Change("dormant", "closed", day: 5), DormancyStep(5), Now("AccountState = N'closed'")]);
        yield return Dormant(
            "A date on the balance row that the records do not say",
            [Now("UnusedSince = '2027-03-02'")],
            "its balance row says that it is unused since 2027-03-02, and its records say 2027-03-01.");
        yield return Dormant(
            "A date on the balance row that is not that of the last change to open",
            [Change("open", "dormant", day: 2), Change("dormant", "open", day: 3)],
            "its balance row says that it is unused since 2027-03-01, and its records say 2027-03-03.");
        yield return Dormant(
            "Made open by eod",
            [Change("open", "dormant", day: 2), EodChange(5, since: 1, from: "dormant", to: "open"), Now("UnusedSince = '2027-03-05'")],
            "its change of state 2 is EOD's, and is from dormant to open, asked for by eod under EOD-DOR-2027-03-05-{id}, and not from open to dormant, asked for by eod under EOD-DOR-2027-03-05-{id}.");
        yield return Dormant(
            "A request id of EOD's that an operator took",
            [EodChange(4, since: 1, by: "local"), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and is from open to dormant, asked for by local under EOD-DOR-2027-03-04-{id}, and not from open to dormant, asked for by eod under EOD-DOR-2027-03-04-{id}.");
        yield return Dormant(
            "A change by eod under the request id of another date",
            [EodChange(5, since: 1, request: "EOD-DOR-2027-03-04-"), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and is from open to dormant, asked for by eod under EOD-DOR-2027-03-04-{id}, and not from open to dormant, asked for by eod under EOD-DOR-2027-03-05-{id}.");
        yield return Dormant(
            "Made dormant by EOD under a product that sets no period",
            ["UPDATE core.Product SET DormancyPeriodDays = NULL", EodChange(4, since: 1), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and its product sets no dormancy period.");
        yield return Dormant(
            "Made dormant by EOD with no product",
            ["UPDATE core.Account SET ProductCode = NULL", EodChange(4, since: 1), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and it has no product.");
        yield return Dormant(
            "Made dormant by EOD before its dormancy date",
            [EodChange(3, since: 1), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and was made on 2027-03-03, before its dormancy date 2027-03-04.");
        yield return Dormant(
            "Made dormant by EOD again before the dormancy date that its opening gave it",
            [EodChange(4, since: 1), Change("dormant", "open", day: 6), EodChange(8, since: 6), Now("AccountState = N'dormant', UnusedSince = '2027-03-06'")],
            "its change of state 3 is EOD's, and was made on 2027-03-08, before its dormancy date 2027-03-09.");
        yield return Dormant(
            "Made dormant by EOD for another date than the one since which it was unused",
            [EodChange(5, since: 2), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and gives the reason 'Unused since 2027-03-02, for 3 business dates.' and not 'Unused since 2027-03-01, for 3 business dates.'.");
        yield return Dormant(
            "Made dormant by EOD for another period than that of its product",
            [EodChange(4, since: 1, days: 2), Now("AccountState = N'dormant'")],
            "its change of state 1 is EOD's, and gives the reason 'Unused since 2027-03-01, for 2 business dates.' and not 'Unused since 2027-03-01, for 3 business dates.'.");
        yield return Dormant(
            "Open after the dormancy step of its dormancy date",
            [DormancyStep(3), DormancyStep(4)],
            "it is open, its dormancy date is 2027-03-04, and the dormancy step ended for 2027-03-04.");
        yield return Dormant(
            "Open after the dormancy step of a date that is later than its dormancy date",
            [DormancyStep(6)],
            "it is open, its dormancy date is 2027-03-04, and the dormancy step ended for 2027-03-06.");
    }

    private static TestCaseData Dormant(string name, string[] statements, params string[] expected) => new TestCaseData(statements, expected).SetName(name);

    [TestCaseSource(nameof(Dormancy))]
    public async Task The_check_names_an_account_whose_dormancy_is_not_as_the_rule_says(string[] statements, string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        var account = (await database.OpenAccount(await database.OpenProduct(Nzd, dormancyPeriod: DormancyPeriod.Of(3)))).Value;
        await CloseAlone(database, 9);

        await Run(database, account, statements);

        var id = await Sql.Scalar(database.Owner, "SELECT AccountId FROM core.Account");
        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(expected.Select(line => $"the account {account}: {line.Replace("{id}", $"{id}", StringComparison.Ordinal)}")));
    }

    /// <summary>PE5 R5 and R21: a credit counts, by its booking date, and neither an interest payment nor a reversal does.</summary>
    [Test]
    public async Task The_date_since_which_an_account_is_unused_is_held_to_its_movements_that_are_no_reversal()
    {
        await using var database = await OfTwoCurrencies();
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var account = (await database.OpenAccount(await database.OpenProduct(Nzd, deposits, dormancyPeriod: DormancyPeriod.Of(3)))).Value;
        var names = new Dictionary<string, string> { ["cash"] = cash.Value, ["deposits"] = deposits.Value, ["first"] = account };
        await CloseAlone(database, 9);
        await Write(database, names, "P-1", Paid, bookingDate: "2027-03-02");
        await Write(database, names, "P-2", "7: cash > deposits first 2", bookingDate: "2027-03-03");
        await Write(database, names, "P-3", "100 1: cash < deposits first 3", bookingDate: "2027-03-04");
        await Run(database, account, "UPDATE core.Posting SET PostingKind = N'interest' WHERE PostingReference = N'P-2'", Now("KeptBalance = 7, LastLineNumber = 3, UnusedSince = '2027-03-04'"));

        Assert.That(
            await SubledgerBooks.Problems(database),
            Is.EqualTo(new[] { $"the account {account}: its balance row says that it is unused since 2027-03-04, and its records say 2027-03-02." }));

        // A credit after EOD made it dormant is a use, and nothing of what EOD decided by.
        await Write(database, names, "P-4", "1: cash > deposits first 4", bookingDate: "2027-03-07");
        await Run(database, account, EodChange(5, since: 2), DormancyStep(5), Now("KeptBalance = 8, LastLineNumber = 4, AccountState = N'dormant', UnusedSince = '2027-03-07'"));

        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>
    /// What was taken on, by statements that the test runs as the owner login, and every line that the check gives (MG3 R34). The account has a number that the
    /// core does not issue and a product with a dormancy period of 3, and its opening date is 2027-03-01, the first business date.
    /// </summary>
    private static IEnumerable<TestCaseData> WhatWasTakenOn()
    {
        const string unused = "UnusedSince = '2025-09-09'";
        const string another = "OPN-000001-A-7001";
        yield return OfATakingOn(
            "Taken on with money, two holds and an account freeze",
            [TakenOn(), Opening(100), BroughtHold(1, 60), BroughtHold(2, 40), BroughtFreeze(), Now($"KeptBalance = 100, LastLineNumber = 1, AmountOnHold = 100, AccountFreezeId = 1, FreezeBlocks = N'debits', {unused}")]);
        yield return OfATakingOn("Taken on with nothing", [TakenOn(), Now(unused)]);
        yield return OfATakingOn(
            "Taken on, made dormant by EOD on its opening date, and made open again",
            [TakenOn(), Now("UnusedSince = '2027-03-05'"), EodChange(1, since: 1).Replace("Unused since 2027-03-01", "Unused since 2025-09-09", StringComparison.Ordinal), Change("dormant", "open", day: 5)]);
        yield return OfATakingOn(
            "Taken on with a hold and an account freeze which were released and lifted since",
            [TakenOn(), Opening(100), BroughtHold(1, 60), BroughtFreeze(), Release(1, day: 2), Lift(1, day: 3), Now($"KeptBalance = 100, LastLineNumber = 1, {unused}")]);
        yield return OfATakingOn(
            "An opening posting of an account that was not taken on",
            [Opening(100), Now("KeptBalance = 100, LastLineNumber = 1")],
            "its line 1 is of an opening posting, and it was not taken on.");
        yield return OfATakingOn(
            "An opening posting that debits its account",
            [TakenOn(), Opening(100, side: "debit"), Now($"KeptBalance = -100, LastLineNumber = 1, {unused}")],
            "its line 1 is of an opening posting, and is a debit.");
        yield return OfATakingOn(
            "An opening posting that is not the first line of its account",
            [TakenOn(), Opening(5, reference: "'P-1'", kind: "interest"), Opening(100, line: 2), Now($"KeptBalance = 105, LastLineNumber = 2, {unused}")],
            "its line 2 is of an opening posting, which makes the first line of an account.");
        yield return OfATakingOn(
            "An opening posting that was booked after the opening date of its account",
            [TakenOn(), Opening(100, day: 2), Now($"KeptBalance = 100, LastLineNumber = 1, {unused}")],
            "its line 1 is of an opening posting that was booked on 2027-03-02, and it was opened on 2027-03-01.");
        yield return OfATakingOn(
            "An opening posting that names another batch than the take-on record",
            [TakenOn(batch: 2), Opening(100), Now($"KeptBalance = 100, LastLineNumber = 1, {unused}")],
            "its line 1 is of the opening posting OPN-000001-A-{id}, and it was taken on under OPN-000002-A-{id}.");
        yield return OfATakingOn(
            "An opening posting that names another account",
            [TakenOn(), Opening(100, reference: $"'{another}'"), Now($"KeptBalance = 100, LastLineNumber = 1, {unused}")],
            $"its line 1 is of the opening posting {another}, and it was taken on under OPN-000001-A-{{id}}.");
        yield return OfATakingOn(
            "A hold and an account freeze of a taking on, on an account that was not taken on",
            [BroughtHold(1, 60), BroughtFreeze(), Now("AmountOnHold = 60, AccountFreezeId = 1, FreezeBlocks = N'debits'")],
            "its hold 1 has the request id TKO-H-{id}-1, and it was not taken on.",
            "its account freeze 1 has the request id TKO-F-{id}, and it was not taken on.",
            "the holds that it was taken on with add up to 60, and its opening posting is of 0.");
        yield return OfATakingOn(
            "A hold and an account freeze of a taking on that were placed after the opening date",
            [TakenOn(), Opening(100), BroughtHold(1, 60, day: 2), BroughtFreeze(day: 3), Now($"KeptBalance = 100, LastLineNumber = 1, AmountOnHold = 60, AccountFreezeId = 1, FreezeBlocks = N'debits', {unused}")],
            "its hold 1 has the request id TKO-H-{id}-1, and was placed on 2027-03-02, and not on its opening date 2027-03-01.",
            "its account freeze 1 has the request id TKO-F-{id}, and was placed on 2027-03-03, and not on its opening date 2027-03-01.");
        yield return OfATakingOn(
            "A hold and an account freeze under the request ids of a taking on of another account",
            [TakenOn(), Opening(100), BroughtHold(1, 60, account: "7001"), BroughtFreeze(account: "7001"), Now($"KeptBalance = 100, LastLineNumber = 1, AmountOnHold = 60, AccountFreezeId = 1, FreezeBlocks = N'debits', {unused}")],
            "its hold 1 has the request id TKO-H-7001-1, which is none of its own.",
            "its account freeze 1 has the request id TKO-F-7001, which is none of its own.");
        yield return OfATakingOn(
            "Holds that add up to more than the opening posting, which a later credit covers",
            [TakenOn(), Opening(100), BroughtHold(1, 60), BroughtHold(2, 41), Opening(5, reference: "'P-1'", kind: "interest", line: 2), Now($"KeptBalance = 105, LastLineNumber = 2, AmountOnHold = 101, {unused}")],
            "the holds that it was taken on with add up to 101, and its opening posting is of 100.");
        yield return OfATakingOn(
            "Holds of an account that was taken on with nothing",
            [TakenOn(), BroughtHold(1, 60), Now($"AmountOnHold = 60, {unused}")],
            "the holds that it was taken on with add up to 60, and its opening posting is of 0.");
        yield return OfATakingOn(
            "A balance row with the opening date in the place of the day that the account brought",
            [TakenOn()],
            "its balance row says that it is unused since 2027-03-01, and its records say 2025-09-09.");
        yield return OfATakingOn(
            "Made dormant by EOD before the dormancy date that the day which it brought gives",
            [TakenOn(unusedSince: "2027-02-28"), EodChange(2, since: 1).Replace("Unused since 2027-03-01", "Unused since 2027-02-28", StringComparison.Ordinal), Now("AccountState = N'dormant', UnusedSince = '2027-02-28'")],
            "its change of state 1 is EOD's, and was made on 2027-03-02, before its dormancy date 2027-03-03.");
    }

    private static TestCaseData OfATakingOn(string name, string[] statements, params string[] expected) => new TestCaseData(statements, expected).SetName(name);

    [TestCaseSource(nameof(WhatWasTakenOn))]
    public async Task The_check_names_an_account_that_was_not_taken_on_as_the_rules_say(string[] statements, string[] expected)
    {
        await using var database = await OfTwoCurrencies();
        await database.OpenGlAccount(GlAccountType.Asset, Nzd);
        var opened = await database.OpenAccount(await database.OpenProduct(Nzd, dormancyPeriod: DormancyPeriod.Of(3)));
        await CloseAlone(database, 9);
        await Run(database, OfTheLegacyBank, $"UPDATE core.Account SET AccountNumber = N'{OfTheLegacyBank}' WHERE AccountNumber = N'{opened}'");

        await Run(database, OfTheLegacyBank, statements);

        var id = await Sql.Scalar(database.Owner, "SELECT AccountId FROM core.Account");
        Assert.That(
            await SubledgerBooks.Problems(database),
            Is.EqualTo(expected.Select(line => $"the account {OfTheLegacyBank}: {line.Replace("{id}", $"{id}", StringComparison.Ordinal)}")));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty, "the check of the ledger sees nothing of it");
    }

    /// <summary>MG3 R11 and R34: which numbers are the core's the check asks the account number rule that the test gives.</summary>
    [Test]
    public async Task A_customer_and_an_account_that_were_taken_on_with_a_number_that_the_core_issues_are_named()
    {
        await using var database = await OfTwoCurrencies();
        await database.TakeOnCustomer("C000001");
        var (customer, account) = (await database.OpenCustomer(), await database.OpenAccount(Nzd));
        await Run(database, account.Value, TakenOn(), Now("UnusedSince = '2025-09-09'"), $"INSERT INTO core.CustomerTakenOn (CustomerNumber, BatchNumber) VALUES (N'{customer}', 1)");

        Assert.That(await SubledgerBooks.Problems(database), Is.EqualTo(new[]
        {
            $"the customer {customer}: it was taken on, and its number is one that the core issues.", $"the account {account}: it was taken on, and its number is one that the core issues.",
        }));

        var another = new NewZealandAccountNumberRule("99", "0001", 0, 49_999);
        Assert.That(await SubledgerBooks.Problems(database, another), Is.EqualTo(new[] { $"the customer {customer}: it was taken on, and its number is one that the core issues." }));

        await Run(database, account.Value, $"UPDATE core.Account SET AccountNumber = N'{OfTheLegacyBank}' WHERE AccountNumber = N'{account}'", "DELETE FROM core.CustomerTakenOn WHERE CustomerNumber LIKE N'C1%'");
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(
            await SubledgerBooks.Problems(database, another), Is.EqualTo(new[] { $"the account {OfTheLegacyBank}: it was taken on, and its number is one that the core issues." }));
    }

    /// <summary>An account number that the core does not issue.</summary>
    private const string OfTheLegacyBank = "99-0001-0000037-000";

    private static string TakenOn(int batch = 1, string unusedSince = "2025-09-09") =>
        $"INSERT INTO core.AccountTakenOn (AccountId, BatchNumber, AsAt, FirstOpenedOn, UnusedSince) VALUES ({Its}, {batch}, '2027-02-28', '2025-03-22', '{unusedSince}')";

    /// <summary>An opening posting of the account, or a posting of the bank's own that is none.</summary>
    private static string Opening(decimal amount, string side = "credit", int line = 1, int day = 1, string? reference = null, string kind = "opening")
    {
        var posting =
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
            $"VALUES ({reference ?? $"CONCAT(N'OPN-000001-A-', {Its})"}, N'{kind}', '2027-03-0{day}', '2027-03-0{day}', {At}, N'test', NULL, NULL); DECLARE @posting bigint = SCOPE_IDENTITY(); ";
        string Line(int place, bool ofTheAccount) =>
            "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
            FormattableString.Invariant($"SELECT @posting, {place}, GlAccountId, N'{(place == 1 ? "debit" : "credit")}', {amount}, Currency, HasSubledger, ") +
            $"{(ofTheAccount ? $"{Its}, {line}" : "NULL, NULL")} FROM core.GlAccount WHERE GlAccountNumber = " +
            $"{(ofTheAccount ? $"(SELECT GlAccountNumber FROM core.Account WHERE AccountId = {Its})" : "(SELECT MIN(GlAccountNumber) FROM core.GlAccount WHERE GlAccountType = N'asset')")}; ";
        return posting + Line(1, side == "debit") + Line(2, side == "credit");
    }

    private static string BroughtHold(int place, decimal amount, int day = 1, string? account = null) => Hold(amount, day).Replace(
        "CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID())))", $"CONCAT(N'TKO-H-', {account ?? Its}, N'-{place}')", StringComparison.Ordinal);

    private static string BroughtFreeze(int day = 1, string? account = null) => Freeze(day: day).Replace(
        "CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID())))", $"CONCAT(N'TKO-F-', {account ?? Its})", StringComparison.Ordinal);

    /// <summary>A change of state as EOD makes one, but for what the test gives otherwise.</summary>
    private static string EodChange(int day, int since, int days = 3, string from = "open", string to = "dormant", string by = "eod", string? request = null) =>
        "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
        $"VALUES ({Its}, N'{from}', N'{to}', N'Unused since 2027-03-0{since}, for {days} business dates.', '2027-03-0{day}', N'{by}', {At}, " +
        $"CONCAT(N'{request ?? $"EOD-DOR-2027-03-0{day}-"}', {Its}))";

    /// <summary>The dormancy step of a date, which began and ended.</summary>
    private static string DormancyStep(int day) =>
        $"INSERT INTO core.EodStepBegun (BusinessDate, Step, DateState, BegunAt) VALUES ('2027-03-0{day}', N'makeDormant', N'closing', {At}); " +
        $"INSERT INTO core.EodStepEnded (EodStepId, Counted, EndedAt) VALUES (SCOPE_IDENTITY(), 0, {At})";

    /// <summary>Closes so many business dates by the ledger alone, with no step.</summary>
    private static async Task CloseAlone(TestDatabase database, int dates)
    {
        var closing = new BusinessDateClosing(
            LedgerStore.Transactions(database.Core), new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System, NullLogger<BusinessDateClosing>.Instance);
        for (var date = BusinessDate.Of(2027, 3, 1); date < BusinessDate.Of(2027, 3, 1).AddDays(dates); date = date.AddDays(1))
        {
            await closing.Start(date, CancellationToken.None);
            Assert.That(await closing.Finish(date, CancellationToken.None), Is.InstanceOf<FinishCloseOutcome.Closed>());
        }
    }

    private const string Its = "(SELECT AccountId FROM core.Account WHERE AccountNumber = N'{account}')";
    private const string At = "'2027-03-01T02:00:00+00:00'";

    private static string Now(string set) => $"UPDATE core.AccountBalance SET {set} WHERE AccountId = {Its}";

    private static string Hold(decimal amount, int day = 1) =>
        "INSERT INTO core.Hold (AccountId, Currency, Amount, Reason, PlacedOn, PlacedBy, PlacedAt, RequestId) " +
        FormattableString.Invariant($"VALUES ({Its}, 'NZD', {amount}, N'Test hold', '2027-03-0{day}', N'test', {At}, CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID()))))");

    private static string Release(int hold, int day = 1) =>
        $"INSERT INTO core.HoldRelease (HoldId, Reason, ReleasedOn, ReleasedBy, ReleasedAt) VALUES ({hold}, N'Test release', '2027-03-0{day}', N'test', {At})";

    private static string Freeze(string blocks = "debits", int day = 1) =>
        "INSERT INTO core.AccountFreeze (AccountId, Blocks, Reason, PlacedOn, PlacedBy, PlacedAt, RequestId) " +
        $"VALUES ({Its}, N'{blocks}', N'Test freeze', '2027-03-0{day}', N'test', {At}, CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID()))))";

    private static string Lift(int freeze, int day = 1) =>
        $"INSERT INTO core.AccountFreezeLift (AccountFreezeId, Reason, LiftedOn, LiftedBy, LiftedAt) VALUES ({freeze}, N'Test lifting', '2027-03-0{day}', N'test', {At})";

    private static string Change(string from, string to, int day = 1) =>
        "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
        $"VALUES ({Its}, N'{from}', N'{to}', N'Test change', '2027-03-0{day}', N'test', {At}, CONVERT(nvarchar(35), ABS(CHECKSUM(NEWID()))))";

    private static async Task Run(TestDatabase database, string account, params string[] statements)
    {
        foreach (var statement in statements)
        {
            await Sql.Scalar(database.Owner, statement.Replace("{account}", account, StringComparison.Ordinal));
        }
    }

    [Test]
    public async Task What_the_use_cases_leave_is_whole()
    {
        await using var database = await OfTwoCurrencies();
        var (postings, reversing, _, by) = UseCases(database);
        var (cash, savings) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        await database.OpenAccount(Nzd);
        await database.OpenAccountWith(Money.Of(5m, Usd));
        var (first, second) = (await database.OpenAccountWith(Money.Of(100m, Nzd)), await database.OpenAccount(Nzd, under: savings));

        await Posted(postings.Transfer(LedgerFixtures.PostingReference(), first, second, Money.Of(40m, Nzd), null, null, by, CancellationToken.None));
        var credit = await Posted(postings.Credit(LedgerFixtures.PostingReference(), second, Money.Of(100m, Nzd), cash, null, null, by, CancellationToken.None));
        await Posted(postings.Debit(LedgerFixtures.PostingReference(), second, Money.Of(140m, Nzd), cash, null, null, by, CancellationToken.None));
        await Posted(reversing.Reverse(LedgerFixtures.PostingReference(), credit.PostingId, null, by, CancellationToken.None));

        Assert.That((await new AccountReading(AccountsStore.Contexts(database.Core)).Read(second, CancellationToken.None))?.Balance.Kept, Is.EqualTo(Money.Of(-100m, Nzd)));
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>CL4 R16: with back-dated postings of every use case, one of which left a balance below zero on a day that has passed.</summary>
    [Test]
    public async Task What_back_dated_postings_leave_is_whole()
    {
        await using var database = await OfTwoCurrencies();
        var (postings, reversing, glPostings, by) = UseCases(database);
        var (first, today) = (BusinessDate.Of(2027, 3, 1), BusinessDate.Of(2027, 3, 4));
        var (cash, capital) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Equity, Nzd));
        var (one, other) = (await database.OpenAccount(Nzd), await database.OpenAccount(Nzd));
        await database.MoveTheBusinessDateOn(3);

        var credit = await Posted(postings.Credit(LedgerFixtures.PostingReference(), one, Money.Of(100m, Nzd), cash, first.AddDays(2), null, by, CancellationToken.None));
        var debit = await Posted(postings.Debit(LedgerFixtures.PostingReference(), one, Money.Of(30m, Nzd), cash, first, null, by, CancellationToken.None));
        await Posted(postings.Transfer(LedgerFixtures.PostingReference(), one, other, Money.Of(40m, Nzd), first.AddDays(1), null, by, CancellationToken.None));
        PostingLine[] lines = [PostingLine.Of(cash, Side.Debit, Money.Of(1m, Nzd)), PostingLine.Of(capital, Side.Credit, Money.Of(1m, Nzd))];
        var gl = await glPostings.Post(LedgerFixtures.PostingReference(), lines, first, null, by, CancellationToken.None);
        await database.MoveTheBusinessDateOn(1);
        var reversal = await Posted(reversing.Reverse(LedgerFixtures.PostingReference(), debit.PostingId, null, by, CancellationToken.None));

        Assert.That((credit.BookingDate, credit.ValueDate), Is.EqualTo((today, first.AddDays(2))));
        Assert.That((debit.BookingDate, debit.ValueDate), Is.EqualTo((today, first)));
        Assert.That(gl, Is.InstanceOf<GlPostingOutcome.Answered>().With.Property(nameof(GlPostingOutcome.Answered.Outcome)).InstanceOf<PostingOutcome.Posted>());
        Assert.That((reversal.BookingDate, reversal.ValueDate), Is.EqualTo((today.AddDays(1), first)));
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task A_line_that_the_engine_was_given_for_an_account_of_the_tests_own_making_is_found()
    {
        await using var database = await OfTwoCurrencies();
        var (cash, deposits) = (await database.OpenGlAccount(GlAccountType.Asset, Nzd), await database.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));
        var engine = new PostingEngine(new BusinessDateTaking(new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System), TimeProvider.System);
        PostingLine[] lines =
        [
            PostingLine.Of(cash, Side.Debit, Money.Of(1m, Nzd)), PostingLine.Of(deposits, Side.Credit, Money.Of(1m, Nzd), AccountId.Of(7001), LineNumber.Of(1)),
        ];
        await LedgerStore.Transactions(database.Core).RecordOnce(
            (transaction, token) => engine.Post(transaction, new PostingAsked(LedgerFixtures.PostingReference(), PostingKind.Movement, ValueDate: null, AskedBy.Of("local"), null, lines), token),
            CancellationToken.None);

        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Has.Some.Contains("7001"));
    }

    private static (AccountPostings Postings, PostingReversing Reversing, GlPostings GlPostings, AskedBy By) UseCases(TestDatabase database)
    {
        var (transactions, taking) = (LedgerStore.Transactions(database.Core), new BusinessDateTaking(new BankCalendar(FirstBusinessDate.Zone, EodStartTime.Midnight), TimeProvider.System));
        var (engine, reading) = (new PostingEngine(taking, TimeProvider.System), new PostingReading(LedgerStore.Contexts(database.Core)));
        return (
            new AccountPostings(transactions, taking, engine, reading, NullLogger<AccountPostings>.Instance),
            new PostingReversing(transactions, taking, engine, reading, NullLogger<PostingReversing>.Instance),
            new GlPostings(transactions, engine, NullLogger<GlPostings>.Instance),
            AskedBy.Of("local"));
    }

    private static async Task<AccountPostingOutcome.Posted> Posted(Task<AccountPostingOutcome> asked)
    {
        var outcome = await asked;
        Assert.That(outcome, Is.InstanceOf<AccountPostingOutcome.Posted>());
        return (AccountPostingOutcome.Posted)outcome;
    }

    private static Task<TestDatabase> OfTwoCurrencies() =>
        TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd, Usd]);

    private static async Task Write(
        TestDatabase database, Dictionary<string, string> names, string reference, string posting, string bookingDate = "2027-03-01", string valueDate = "2027-03-01")
    {
        var (head, body) = (posting.Split(": ")[0].Split(' '), posting.Split(": ")[1]);
        var debitFirst = body.Contains(" > ", StringComparison.Ordinal);
        await Sql.Scalar(
            database.Owner,
            "INSERT INTO core.Posting (PostingReference, PostingKind, BookingDate, ValueDate, RecordedAt, AskedBy, Narrative, ReversesPostingId) " +
            $"VALUES (N'{reference}', N'movement', '{bookingDate}', '{valueDate}', '2027-03-01T02:00:00+00:00', N'test', NULL, {(head.Length > 1 ? Id($"P-{head[1]}") : "NULL")})");
        foreach (var (place, line) in body.Split(debitFirst ? " > " : " < ").Select((line, at) => (at + 1, line.Split(' '))))
        {
            var account = line.Length == 1 ? "NULL" : names.TryGetValue(line[1], out var number) ? $"(SELECT AccountId FROM core.Account WHERE AccountNumber = N'{number}')" : line[1];
            await Sql.Scalar(
                database.Owner,
                "INSERT INTO core.PostingLine (PostingId, Place, GlAccountId, Side, Amount, Currency, HasSubledger, AccountId, LineNumber) " +
                $"SELECT {Id(reference)}, {place}, GlAccountId, N'{((place == 1) == debitFirst ? "debit" : "credit")}', {head[0]}, Currency, HasSubledger, {account}, {(line.Length == 1 ? "NULL" : line[2])} " +
                $"FROM core.GlAccount WHERE GlAccountNumber = N'{names[line[0]]}'");
        }
    }

    private static string Id(string reference) => $"(SELECT PostingId FROM core.Posting WHERE PostingReference = N'{reference}')";
}
