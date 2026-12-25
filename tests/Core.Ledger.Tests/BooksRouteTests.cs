using System.Net;
using System.Text.Json;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R24 and R25, CL4 R14 and CL6 R16: the nine operator routes of the chart, of the trial balance and of postings, in the operator frame. Ana is the operator.</summary>
public sealed class BooksRouteTests : PostingFixture
{
    private const string LedgerCurrencies = "/operator/core/ledger-currencies";
    private const string GlAccounts = "/operator/core/gl-accounts";
    private const string PostingsPath = "/operator/core/postings";
    private const string TrialBalancePath = "/operator/core/trial-balance";

    private OperatorRouteProgram _program = null!;

    [TearDown]
    public async Task EndTheProgram()
    {
        if (_program is not null)
        {
            await _program.DisposeAsync();
        }
    }

    [Test]
    public async Task A_currency_is_kept_and_the_chart_gives_what_there_is()
    {
        await InFastForward();
        await Start();
        await Answers(_program.Get(GlAccounts), """{"ledgerCurrencies":[],"glAccounts":[]}""");

        await Answers(_program.Post(LedgerCurrencies, """{ "currency": "NZD" }"""), """{"outcome":"kept"}""");
        await Answers(_program.Post(LedgerCurrencies, """{ "currency": "NZD" }"""), """{"outcome":"alreadyKept"}""");
        await _program.Post(LedgerCurrencies, """{ "currency": "JPY" }""");
        await _program.Post(GlAccounts, Account("2010-NZD", "Customer deposits (NZD)", "liability", "NZD", "true"));
        await _program.Post(GlAccounts, Account("1010-NZD", "Settlement (NZD)", "asset", "NZD", "false"));

        await Answers(
            _program.Get(GlAccounts),
            """{"ledgerCurrencies":[{"currency":"JPY","keptDate":"2027-03-01","keptBy":"ana","keptDateTime":"2027-03-01T02:00:00Z"},{"currency":"NZD","keptDate":"2027-03-01","keptBy":"ana","keptDateTime":"2027-03-01T02:00:00Z"}],"glAccounts":[{"glAccountNumber":"1010-NZD","name":"Settlement (NZD)","glAccountType":"asset","currency":"NZD","hasSubledger":false,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"},{"glAccountNumber":"2010-NZD","name":"Customer deposits (NZD)","glAccountType":"liability","currency":"NZD","hasSubledger":true,"openedDate":"2027-03-01","openedBy":"ana","openedDateTime":"2027-03-01T02:00:00Z"}]}""");
    }

    [TestCase("""{ "currency": "XXX" }""", "currency")]
    [TestCase("""{ "currency": "nzd" }""", "currency")]
    [TestCase("""{ "currency": "NZD", "code": "NZD" }""", "code")]
    public async Task A_currency_outside_its_form_answers_400(string body, string named)
    {
        await OnTheSharedDatabase();
        await Start();

        AssertInvalid(await _program.Post(LedgerCurrencies, body), named);
    }

    [Test]
    public async Task A_GL_account_is_opened_and_each_other_answer_is_a_result()
    {
        await InFastForward("NZD");
        await Start();
        var deposits = Account("2010-NZD", "Customer deposits (NZD)", "liability", "NZD", "true");

        await Answers(_program.Post(GlAccounts, deposits), """{"outcome":"opened"}""");
        await Answers(_program.Post(GlAccounts, deposits), """{"outcome":"alreadyOpen"}""");
        await Answers(
            _program.Post(GlAccounts, Account("2010-NZD", "Deposits", "asset", "NZD", "false")),
            """{"outcome":"openOtherwise","name":"Customer deposits (NZD)","glAccountType":"liability","currency":"NZD","hasSubledger":true}""");
        await Answers(_program.Post(GlAccounts, Account("1010-JPY", "Settlement (JPY)", "asset", "JPY", "false")), """{"outcome":"notALedgerCurrency"}""");
        await Answers(_program.Post(GlAccounts, Account("1020-NZD", "Settlement (NZD)", "asset", "NZD", "true")), """{"outcome":"noSubledgerForType"}""");
    }

    [TestCase("""{ "glAccountNumber": "1010-nzd", "name": "Cash", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""", "glAccountNumber")]
    [TestCase("""{ "glAccountNumber": "1010", "name": "", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""", "name")]
    [TestCase("""{ "glAccountNumber": "1010", "name": "Cash", "glAccountType": "Asset", "currency": "NZD", "hasSubledger": false }""", "glAccountType")]
    [TestCase("""{ "glAccountNumber": "1010", "name": "Cash", "glAccountType": "asset", "currency": "XXX", "hasSubledger": false }""", "currency")]
    [TestCase("""{ "glAccountNumber": "1010", "name": "Cash", "glAccountType": "asset", "currency": "NZD", "hasSubledger": "true" }""", "hasSubledger")]
    [TestCase("""{ "glAccountNumber": "1010", "name": "Cash", "glAccountType": "asset", "currency": "NZD" }""", "hasSubledger")]
    public async Task A_GL_account_outside_its_form_answers_400_and_opens_nothing(string body, string named)
    {
        await InFastForward("NZD");
        await Start();

        AssertInvalid(await _program.Post(GlAccounts, body), named);

        Assert.That((await Chart.Read(CancellationToken.None)).GlAccounts, Is.Empty);
    }

    [Test]
    public async Task The_balance_of_a_GL_account_is_given_as_the_books_stand()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m)));
        await Posted(Asked(Debit(capital, 250.5m), Credit(cash, 250.5m)));

        await Answers(
            _program.Get($"{GlAccounts}/{cash}"),
            $$$"""{"outcome":"found","glAccountNumber":"{{{cash}}}","name":"Asset of a test","glAccountType":"asset","currency":"NZD","hasSubledger":false,"openedDate":"2030-01-01","openedBy":"test-fixture","openedDateTime":"2027-03-01T02:00:00Z","debits":{"amount":"100.00","currency":"NZD"},"credits":{"amount":"250.50","currency":"NZD"},"balance":{"amount":"-150.50","currency":"NZD"}}""");
        await Answers(_program.Get($"{GlAccounts}/{LedgerFixtures.GlAccountNumber()}"), """{"outcome":"unknownGlAccount"}""");
        AssertInvalid(await _program.Get($"{GlAccounts}/1010_NZD"), "glAccountNumber");
    }

    [Test]
    public async Task The_balance_of_a_GL_account_is_given_as_the_books_stood_at_a_close()
    {
        await InFastForward("NZD");
        await Start();
        var (cash, capital) = (await Cash(), await Capital());
        await Posted(Asked(Debit(cash, 100m), Credit(capital, 100m)));
        await Close(First);
        await Posted(Asked(Debit(cash, 40m), Credit(capital, 40m)));

        await Answers(
            _program.Get($"{GlAccounts}/{cash}/balances/2027-03-01"),
            $$$"""{"outcome":"found","glAccountNumber":"{{{cash}}}","name":"Asset of a test","glAccountType":"asset","currency":"NZD","hasSubledger":false,"openedDate":"2027-03-01","openedBy":"test-fixture","openedDateTime":"2027-03-01T02:00:00Z","businessDate":"2027-03-01","debits":{"amount":"100.00","currency":"NZD"},"credits":{"amount":"0.00","currency":"NZD"},"balance":{"amount":"100.00","currency":"NZD"}}""");
        await Answers(_program.Get($"{GlAccounts}/{cash}/balances/2027-03-02"), """{"outcome":"notClosed","businessDate":"2027-03-02"}""");
        await Answers(_program.Get($"{GlAccounts}/{cash}/balances/2027-02-28"), """{"outcome":"unknownBusinessDate"}""");
        await Answers(_program.Get($"{GlAccounts}/{LedgerFixtures.GlAccountNumber()}/balances/2027-03-01"), """{"outcome":"unknownGlAccount"}""");
        AssertInvalid(await _program.Get($"{GlAccounts}/{cash}/balances/2027-03-1"), "businessDate");
        AssertInvalid(await _program.Get($"{GlAccounts}/1010_NZD/balances/2027-03-01"), "glAccountNumber");
    }

    [Test]
    public async Task A_GL_posting_is_made_once_and_read()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, capital, reference) = (await Cash(), await Capital(), AReference());
        var body = Posting(reference, Line(cash, "debit", "1000000.00"), Line(capital, "credit", "1000000.00"));

        var answer = await _program.Post(PostingsPath, body);

        var row = (await Row(PostingReference.Of(reference)))!;
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{row.PostingId}}","bookingDate":"2030-01-01","valueDate":"2030-01-01"}""")));
        await Answers(_program.Post(PostingsPath, body), $$"""{"outcome":"alreadyPosted","postingId":"{{row.PostingId}}","bookingDate":"2030-01-01","valueDate":"2030-01-01"}""");
        await Answers(
            _program.Get($"{PostingsPath}/{row.PostingId}"),
            $$$"""{"outcome":"found","postingId":"{{{row.PostingId}}}","postingReference":"{{{reference}}}","postingKind":"movement","bookingDate":"2030-01-01","valueDate":"2030-01-01","recordedDateTime":"2027-03-01T02:00:00Z","askedBy":"ana","lines":[{"glAccountNumber":"{{{cash}}}","side":"debit","amount":{"amount":"1000000.00","currency":"NZD"}},{"glAccountNumber":"{{{capital}}}","side":"credit","amount":{"amount":"1000000.00","currency":"NZD"}}]}""");
    }

    [Test]
    public async Task A_GL_posting_may_be_given_a_value_date_within_the_books()
    {
        await OnTheSharedDatabase();
        await Start();
        var (reference, refused) = (AReference(), AReference());
        string[] lines = [Line(await Cash(), "debit", "1.00"), Line(await Capital(), "credit", "1.00")];

        var answer = await _program.Post(PostingsPath, Dated(reference, "2030-01-01", lines));

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        var id = (await Row(PostingReference.Of(reference)))!.PostingId;
        Assert.That(answer, Is.EqualTo((HttpStatusCode.OK, $$"""{"outcome":"posted","postingId":"{{id}}","bookingDate":"2030-01-01","valueDate":"2030-01-01"}""")));
        await Answers(
            _program.Post(PostingsPath, Posting(reference, lines)), $$"""{"outcome":"alreadyPosted","postingId":"{{id}}","bookingDate":"2030-01-01","valueDate":"2030-01-01"}""");
        await Answers(
            _program.Post(PostingsPath, Dated(refused, "2030-01-02", lines)), """{"outcome":"refused","reason":"valueDateAfterBusinessDate","businessDate":"2030-01-01"}""");
        await Answers(
            _program.Post(PostingsPath, Dated(refused, "2029-12-31", lines)),
            """{"outcome":"refused","reason":"valueDateBeforeFirstBusinessDate","firstBusinessDate":"2030-01-01"}""");
        Assert.That(await Row(PostingReference.Of(refused)), Is.Null);
    }

    [Test]
    public async Task A_back_dated_GL_posting_is_another_one_with_another_value_date()
    {
        await InFastForward("NZD");
        await Start();
        string[] lines = [Line(await Cash(), "debit", "1.00"), Line(await Capital(), "credit", "1.00")];
        await OnDay(3);

        await Answers(_program.Post(PostingsPath, Dated("OP-1", "2027-03-01", lines)), """{"outcome":"posted","postingId":"1","bookingDate":"2027-03-03","valueDate":"2027-03-01"}""");
        await Answers(_program.Post(PostingsPath, Dated("OP-1", "2027-03-02", lines)), """{"outcome":"refused","reason":"referenceUsed","postingId":"1"}""");
    }

    [Test]
    public async Task A_GL_posting_that_breaks_a_rule_of_bookkeeping_is_a_result_with_its_reason()
    {
        await OnTheSharedDatabase();
        await Start();
        var (cash, capital, deposits, cashInUsd, unknown) = (await Cash(), await Capital(), await Deposits(), await Cash(Usd), LedgerFixtures.GlAccountNumber());

        await Refuses("""{"outcome":"refused","reason":"tooFewLines"}""");
        await Refuses("""{"outcome":"refused","reason":"tooFewLines"}""", Line(cash, "debit", "100.00"));
        await Refuses("""{"outcome":"refused","reason":"unbalanced","currencies":["NZD"]}""", Line(cash, "debit", "100.00"), Line(capital, "credit", "99.99"));
        await Refuses("""{"outcome":"refused","reason":"unbalanced","currencies":["NZD","USD"]}""", Line(cash, "debit", "100.00"), Line(cashInUsd, "credit", "100.00", "USD"));
        await Refuses($$"""{"outcome":"refused","reason":"unknownGlAccount","line":2,"glAccountNumber":"{{unknown}}"}""", Line(cash, "debit", "100.00"), Line(unknown, "credit", "100.00"));
        await Refuses("""{"outcome":"refused","reason":"wrongCurrency","line":1,"currency":"NZD"}""", Line(cash, "debit", "100.00", "USD"), Line(capital, "credit", "100.00", "USD"));
        await Refuses("""{"outcome":"refused","reason":"missingAccount","line":2}""", Line(cash, "debit", "100.00"), Line(deposits, "credit", "100.00"));

        var posted = await Posted(Asked(Debit(cash, 1m), Credit(capital, 1m)) with { Reference = PostingReference.Of(AReference()) });
        var used = (await Postings.Read(posted.PostingId, CancellationToken.None))!.Reference;
        await Answers(
            _program.Post(PostingsPath, Posting(used.Value, Line(cash, "debit", "2.00"), Line(capital, "credit", "2.00"))),
            $$"""{"outcome":"refused","reason":"referenceUsed","postingId":"{{posted.PostingId}}"}""");
    }

    private const string GoodLine = """{ "glAccountNumber": "1010", "side": "debit", "amount": { "amount": "1.00", "currency": "NZD" } }""";

    private static IEnumerable<TestCaseData> NoPostings()
    {
        yield return Case("a reference of another caller", $$"""{ "postingReference": "PAY-1", "lines": [] }""", "'postingReference'");
        yield return Case("a reference that is the prefix alone", $$"""{ "postingReference": "OP-", "lines": [] }""", "'postingReference'");
        yield return Case("a reference of 36 characters", $$"""{ "postingReference": "OP-{{new string('1', 33)}}", "lines": [] }""", "'postingReference'");
        yield return Case("no lines", """{ "postingReference": "OP-1" }""", "'lines'");
        yield return Case("lines as an object", """{ "postingReference": "OP-1", "lines": {} }""", "'lines'");
        yield return Case("a narrative of 141 characters", $$"""{ "postingReference": "OP-1", "narrative": "{{new string('a', 141)}}", "lines": [] }""", "'narrative'");
        foreach (var date in new[] { "\"2030-1-1\"", "\"2030-02-30\"", "\"01/01/2030\"", "\"\"", "20300101" })
        {
            yield return Case($"the value date {date}", $$"""{ "postingReference": "OP-1", "valueDate": {{date}}, "lines": [{{GoodLine}}, {{GoodLine}}] }""", "'valueDate'");
        }

        yield return Second("a line that is a string", "\"debit\"", "Line 2");
        yield return Second("a line that is null", "null", "Line 2");
        yield return Second("a line that names an account", """{ "glAccountNumber": "1010", "side": "debit", "amount": { "amount": "1.00", "currency": "NZD" }, "account": "7001" }""", "'account' of line 2");
        yield return Second("a line with no side", """{ "glAccountNumber": "1010", "amount": { "amount": "1.00", "currency": "NZD" } }""", "'side' of line 2");
        yield return Second("a line whose side is null", """{ "glAccountNumber": "1010", "side": null, "amount": { "amount": "1.00", "currency": "NZD" } }""", "'side' of line 2");
        yield return Second("a side in other letters", """{ "glAccountNumber": "1010", "side": "Debit", "amount": { "amount": "1.00", "currency": "NZD" } }""", "'side' of line 2");
        yield return Second("a GL account number in small letters", """{ "glAccountNumber": "1010-nzd", "side": "debit", "amount": { "amount": "1.00", "currency": "NZD" } }""", "'glAccountNumber' of line 2");
        yield return Second("an amount of zero", Of("\"0.00\""), "'amount.amount' of line 2");
        yield return Second("an amount below zero", Of("\"-1.00\""), "'amount.amount' of line 2");
        yield return Second("an amount with three decimal places in NZD", Of("\"1.005\""), "'amount.amount' of line 2");
        yield return Second("an amount that is a JSON number", Of("1.00"), "'amount.amount' of line 2");
        yield return Second("an amount that is no object", """{ "glAccountNumber": "1010", "side": "debit", "amount": "1.00" }""", "'amount' of line 2");
        yield return Second("an amount with no currency", """{ "glAccountNumber": "1010", "side": "debit", "amount": { "amount": "1.00" } }""", "'amount.currency' of line 2");
        yield return Second("an amount in no currency of the bank", """{ "glAccountNumber": "1010", "side": "debit", "amount": { "amount": "1.00", "currency": "XXX" } }""", "'amount.currency' of line 2");
        yield return Second("a side that is there twice", """{ "glAccountNumber": "1010", "side": "debit", "side": "credit", "amount": { "amount": "1.00", "currency": "NZD" } }""", "twice");

        static TestCaseData Case(string name, string body, string named) => new TestCaseData(body, named).SetName($"A posting with {name} answers 400");
        static TestCaseData Second(string name, string line, string named) => Case(name, $$"""{ "postingReference": "OP-1", "lines": [{{GoodLine}}, {{line}}] }""", named);
        static string Of(string amount) => $$$"""{ "glAccountNumber": "1010", "side": "debit", "amount": { "amount": {{{amount}}}, "currency": "NZD" } }""";
    }

    [TestCaseSource(nameof(NoPostings))]
    public async Task A_posting_outside_its_form_answers_400_and_writes_nothing(string body, string named)
    {
        await OnTheSharedDatabase();
        await Start();

        AssertInvalidWith(await _program.Post(PostingsPath, body), named);

        Assert.That(await Row(PostingReference.Of("OP-1")), Is.Null);
    }

    [Test]
    public async Task A_posting_is_read_with_its_reversal_and_with_the_account_that_a_line_names()
    {
        await InFastForwardWithMadeUpAccounts();
        await Start();
        var (cash, deposits) = (await Cash(), await Deposits());
        var posted = await Posted(Asked(Debit(cash, 100m), CreditOf(deposits, 100m, 7001, 1)));
        await Close(First);
        var undo = Reversal(posted.PostingId, (2, 2));
        var reversed = await Reversed(undo);

        await Answers(
            _program.Get($"{PostingsPath}/{reversed.PostingId}"),
            $$$"""{"outcome":"found","postingId":"{{{reversed.PostingId}}}","postingReference":"{{{undo.Reference}}}","postingKind":"movement","bookingDate":"2027-03-02","valueDate":"2027-03-01","recordedDateTime":"2027-03-01T02:00:00Z","askedBy":"local","reversesPostingId":"{{{posted.PostingId}}}","lines":[{"glAccountNumber":"{{{cash}}}","side":"credit","amount":{"amount":"100.00","currency":"NZD"}},{"glAccountNumber":"{{{deposits}}}","side":"debit","amount":{"amount":"100.00","currency":"NZD"},"accountId":"7001","lineNumber":2}]}""");
        Assert.That(
            (await _program.Get($"{PostingsPath}/{posted.PostingId}")).Body,
            Does.Contain($"\"reversedByPostingId\":\"{reversed.PostingId}\",\"lines\"").And.EndsWith("\"accountId\":\"7001\",\"lineNumber\":1}]}"));
    }

    /// <summary>CL7 R6: a reversal is asked for at the route of Core.Accounts.</summary>
    [Test]
    public void The_table_of_the_ledger_holds_thirteen_routes_and_none_reverses()
    {
        Assert.That(OperatorRoutes.Table, Has.Count.EqualTo(13));
        Assert.That(OperatorRoutes.Table.Select(route => route.Path), Has.None.EqualTo("/operator/core/reversals"));
    }

    [Test]
    public async Task A_posting_that_is_not_there_is_unknown_and_an_id_outside_its_form_answers_400()
    {
        await OnTheSharedDatabase();
        await Start();

        await Answers(_program.Get($"{PostingsPath}/{long.MaxValue}"), """{"outcome":"unknownPosting"}""");
        foreach (var id in new[] { "abc", "017", "+17", "-17", "0", "9223372036854775808" })
        {
            AssertInvalid(await _program.Get($"{PostingsPath}/{id}"), "postingId");
        }
    }

    [Test]
    public async Task With_no_business_date_each_change_is_to_be_tried_again_later_and_each_read_gives_its_result()
    {
        await Empty();
        await Start();

        foreach (var (path, body) in Changes("OP-1"))
        {
            var answer = await _program.Post(path, body);
            using var error = JsonDocument.Parse(answer.Body);
            Assert.That((answer.Status, error.RootElement.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), path);
        }

        await Answers(_program.Get(GlAccounts), """{"ledgerCurrencies":[],"glAccounts":[]}""");
        await Answers(_program.Get($"{GlAccounts}/1010-NZD"), """{"outcome":"unknownGlAccount"}""");
        await Answers(_program.Get($"{GlAccounts}/1010-NZD/balances/2027-03-01"), """{"outcome":"unknownGlAccount"}""");
        await Answers(_program.Get($"{PostingsPath}/17"), """{"outcome":"unknownPosting"}""");
        await Answers(_program.Get(TrialBalancePath), """{"outcome":"found","balanced":true,"currencies":[]}""");
        await Answers(_program.Get($"{TrialBalancePath}/closed-business-dates/2027-03-01"), """{"outcome":"unknownBusinessDate"}""");
    }

    /// <summary>What the trial balance gives of a GL account in NZD.</summary>
    private static string Row(string number, string name, string type, bool hasSubledger, string debits, string credits, string balance, string side) =>
        $$$"""{"glAccountNumber":"{{{number}}}","name":"{{{name}}}","glAccountType":"{{{type}}}","hasSubledger":{{{(hasSubledger ? "true" : "false")}}},"debits":{"amount":"{{{debits}}}","currency":"NZD"},"credits":{"amount":"{{{credits}}}","currency":"NZD"},"balance":{"amount":"{{{balance}}}","currency":"NZD"},"balanceSide":"{{{side}}}"}""";

    /// <summary>What the trial balance gives of NZD, before its GL accounts.</summary>
    private static string OfNzd(string total, string balances) =>
        $$$"""{"currency":"NZD","balanced":true,"debits":{"amount":"{{{total}}}","currency":"NZD"},"credits":{"amount":"{{{total}}}","currency":"NZD"},"debitBalances":{"amount":"{{{balances}}}","currency":"NZD"},"creditBalances":{"amount":"{{{balances}}}","currency":"NZD"},"glAccounts":[""";

    [Test]
    public async Task The_trial_balance_is_given_as_the_books_stand_and_of_a_closed_business_date()
    {
        await InFastForward("JPY", "NZD");
        await Start();
        await _program.Post(GlAccounts, Account("1010-NZD", "Settlement (NZD)", "asset", "NZD", "false"));
        await _program.Post(GlAccounts, Account("2020-NZD", "Capital (NZD)", "equity", "NZD", "false"));
        var (settlement, capital) = (GlAccountNumber.Of("1010-NZD"), GlAccountNumber.Of("2020-NZD"));
        await Posted(Asked(Debit(settlement, 1550m), Credit(capital, 1550m)));
        const string Yen = """{"currency":"JPY","balanced":true,"debits":{"amount":"0","currency":"JPY"},"credits":{"amount":"0","currency":"JPY"},"debitBalances":{"amount":"0","currency":"JPY"},"creditBalances":{"amount":"0","currency":"JPY"},"glAccounts":[]}""";
        var first =
            $"\"balanced\":true,\"currencies\":[{Yen},{OfNzd("1550.00", "1550.00")}" +
            $"{Row("1010-NZD", "Settlement (NZD)", "asset", false, "1550.00", "0.00", "1550.00", "debit")},{Row("2020-NZD", "Capital (NZD)", "equity", false, "0.00", "1550.00", "1550.00", "credit")}]}}]}}";

        await Answers(_program.Get(TrialBalancePath), $"{{\"outcome\":\"found\",{first}");
        await Answers(_program.Get($"{TrialBalancePath}/closed-business-dates/2027-03-01"), """{"outcome":"notClosed","businessDate":"2027-03-01"}""");

        await OnDay(2);
        await _program.Post(GlAccounts, Account("2010-NZD", "Customer deposits (NZD)", "liability", "NZD", "true"));
        await Posted(Asked(Debit(capital, 50m), Credit(settlement, 50m)));

        await Answers(_program.Get($"{TrialBalancePath}/closed-business-dates/2027-03-01"), $"{{\"outcome\":\"found\",\"businessDate\":\"2027-03-01\",{first}");
        await Answers(
            _program.Get(TrialBalancePath),
            $"{{\"outcome\":\"found\",\"balanced\":true,\"currencies\":[{Yen},{OfNzd("1600.00", "1500.00")}" +
            $"{Row("1010-NZD", "Settlement (NZD)", "asset", false, "1550.00", "50.00", "1500.00", "debit")},{Row("2010-NZD", "Customer deposits (NZD)", "liability", true, "0.00", "0.00", "0.00", "credit")}," +
            $"{Row("2020-NZD", "Capital (NZD)", "equity", false, "50.00", "1550.00", "1500.00", "credit")}]}}]}}");
        await Answers(_program.Get($"{TrialBalancePath}/closed-business-dates/2027-03-09"), """{"outcome":"unknownBusinessDate"}""");
    }

    [Test]
    public async Task A_trial_balance_that_is_not_balanced_is_a_result()
    {
        await InFastForward("NZD");
        await Start();
        await _program.Post(GlAccounts, Account("1010-NZD", "Settlement (NZD)", "asset", "NZD", "false"));
        WroteWrongRows = true;
        await Database.WritePosting(First, Debit(GlAccountNumber.Of("1010-NZD"), 25m));

        var answer = await _program.Get(TrialBalancePath);

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(answer.Body, Does.StartWith("""{"outcome":"found","balanced":false,"currencies":[{"currency":"NZD","balanced":false,"debits":{"amount":"25.00","currency":"NZD"},"credits":{"amount":"0.00","currency":"NZD"}"""));
    }

    [Test]
    public async Task A_trial_balance_takes_no_date_but_a_date_and_no_query_parameter()
    {
        await OnTheSharedDatabase();
        await Start();

        foreach (var date in new[] { "2027-02-31", "yesterday", "2027-3-1" })
        {
            AssertInvalid(await _program.Get($"{TrialBalancePath}/closed-business-dates/{date}"), "businessDate");
        }

        AssertError(await _program.Get($"{TrialBalancePath}?currency=NZD"));
        AssertError(await _program.Get($"{TrialBalancePath}/closed-business-dates/2027-03-01?currency=NZD"));

        static void AssertError((HttpStatusCode Status, string Body) answer)
        {
            using var error = JsonDocument.Parse(answer.Body);
            Assert.That((answer.Status, error.RootElement.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.BadRequest, "invalidRequest")));
        }
    }

    [Test]
    public async Task With_no_good_credential_each_answers_401_and_writes_nothing()
    {
        await InFastForward();
        await Start();
        _program.Client.DefaultRequestHeaders.Authorization = new("Bearer", "another0123456789abcdefghijklmnopqrs");

        var answers = new List<(HttpStatusCode Status, string Body)>();
        foreach (var (path, body) in Changes("OP-1"))
        {
            answers.Add(await _program.Post(path, body));
        }

        foreach (var path in new[] { GlAccounts, $"{GlAccounts}/1010-NZD", $"{GlAccounts}/1010-NZD/balances/2027-03-01", $"{PostingsPath}/17", TrialBalancePath, $"{TrialBalancePath}/closed-business-dates/2027-03-01" })
        {
            answers.Add(await _program.Get(path));
        }

        Assert.That(answers.Select(answer => answer.Status).ToList(), Has.Count.EqualTo(9).And.All.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await Chart.Read(CancellationToken.None)).Currencies, Is.Empty);
    }

    /// <summary>One good request for each of the three routes that change something.</summary>
    private static (string Path, string Body)[] Changes(string reference) =>
    [
        (LedgerCurrencies, """{ "currency": "NZD" }"""),
        (GlAccounts, Account("1010-NZD", "Settlement (NZD)", "asset", "NZD", "false")),
        (PostingsPath, Posting(reference, GoodLine, GoodLine)),
    ];

    private async Task Start() => _program = await OperatorRouteProgram.Start(Database.Core, Clock);

    /// <summary>A reference of an operator that no other test has.</summary>
    private static string AReference() => $"OP-{LedgerFixtures.PostingReference()}";

    private static string Account(string number, string name, string type, string currency, string hasSubledger) =>
        $$"""{ "glAccountNumber": "{{number}}", "name": "{{name}}", "glAccountType": "{{type}}", "currency": "{{currency}}", "hasSubledger": {{hasSubledger}} }""";

    private static string Line(GlAccountNumber account, string side, string amount, string currency = "NZD") =>
        $$$"""{ "glAccountNumber": "{{{account}}}", "side": "{{{side}}}", "amount": { "amount": "{{{amount}}}", "currency": "{{{currency}}}" } }""";

    private static string Posting(string reference, params string[] lines) => $$"""{ "postingReference": "{{reference}}", "lines": [{{string.Join(", ", lines)}}] }""";

    private static string Dated(string reference, string valueDate, params string[] lines) =>
        $$"""{ "postingReference": "{{reference}}", "valueDate": "{{valueDate}}", "lines": [{{string.Join(", ", lines)}}] }""";

    private async Task Refuses(string answer, params string[] lines)
    {
        var reference = AReference();

        await Answers(_program.Post(PostingsPath, Posting(reference, lines)), answer);

        Assert.That(await Row(PostingReference.Of(reference)), Is.Null, answer);
    }

    private static async Task Answers(Task<(HttpStatusCode Status, string Body)> request, string body) => Assert.That(await request, Is.EqualTo((HttpStatusCode.OK, body)));

    private static void AssertInvalid((HttpStatusCode Status, string Body) answer, string named) => AssertInvalidWith(answer, $"'{named}'");

    private static void AssertInvalidWith((HttpStatusCode Status, string Body) answer, string text)
    {
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.BadRequest), answer.Body);
        using var error = JsonDocument.Parse(answer.Body);
        Assert.That(error.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(error.RootElement.GetProperty("detail").GetString(), Does.Contain(text));
    }
}
