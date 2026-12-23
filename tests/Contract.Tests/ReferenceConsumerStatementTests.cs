using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MyBank.Contract.Tests;

/// <summary>CH8, Test list, R32: the reference consumer reads end-of-day statements, against made-up banks.</summary>
public sealed partial class ReferenceConsumerStatementTests
{
    private const string Account = "99-0001-0000002-000";
    private const string PayeeInFeed = """, "endToEndId": "pay-1", "counterparty": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" """;
    private const string Harbour = "<Pty><Nm>Harbour Supplies Ltd</Nm></Pty>";
    private const string HarboursAccount = "<Id><Othr><Id>06-0501-0987654-001</Id></Othr></Id>";

    /// <summary>
    /// The feed that the consumer holds: a credit on the 5th; three entries on the 6th, the last of them a payment; and on
    /// the 8th the payment comes back and the bank takes the credit of the 6th back. Its balances are 100, 70, 120, 100, 120 and 70.
    /// </summary>
    private static readonly string[] Feed =
    [
        InFeed("e1", "CRDT", "100.00", 5),
        InFeed("e2", "DBIT", "30.00", 6),
        InFeed("e3", "CRDT", "50.00", 6),
        InFeed("e4", "DBIT", "20.00", 6, PayeeInFeed),
        InFeed("e5", "CRDT", "20.00", 8, PayeeInFeed + """, "returnOf": "e4", "returnReason": "AC04" """),
        InFeed("e6", "DBIT", "50.00", 8, """, "returnOf": "e3" """),
    ];

    private static readonly string E1 = Ntry("e1", "CRDT", "100.00", 5);
    private static readonly string E2 = Ntry("e2", "DBIT", "30.00", 6);
    private static readonly string E3 = Ntry("e3", "CRDT", "50.00", 6);
    private static readonly string E4 = Ntry("e4", "DBIT", "20.00", 6, $"<Refs><EndToEndId>pay-1</EndToEndId></Refs><RltdPties><Cdtr>{Harbour}</Cdtr><CdtrAcct>{HarboursAccount}</CdtrAcct></RltdPties><RmtInf><Ustrd>Order 88</Ustrd></RmtInf>");
    private static readonly string E5 = Ntry("e5", "CRDT", "20.00", 8, $"<Refs><EndToEndId>pay-1</EndToEndId><Prtry><Tp>returnOf</Tp><Ref>e4</Ref></Prtry></Refs><RltdPties><Dbtr>{Harbour}</Dbtr><DbtrAcct>{HarboursAccount}</DbtrAcct></RltdPties><RmtInf><Ustrd>Order 88</Ustrd></RmtInf><RtrInf><Rsn><Cd>AC04</Cd></Rsn></RtrInf>");
    private static readonly string E6 = Ntry("e6", "DBIT", "50.00", 8, "<Refs><Prtry><Tp>returnOf</Tp><Ref>e3</Ref></Prtry></Refs>", reversal: true);

    private static readonly string Fifth = Statement(5, "s5", 0m, 100m, E1);
    private static readonly string Sixth = Statement(6, "s6", 100m, 100m, E2, E3, E4);
    private static readonly string Seventh = Statement(7, "s7", 100m, 100m);
    private static readonly string Eighth = Statement(8, "s8", 100m, 70m, E5, E6);

    [Test]
    public async Task It_asks_by_the_path_of_the_description_and_reads_the_document()
    {
        var asked = new List<string>();
        var consumer = await Holding(Feed, asked, Xml(Eighth));

        var stated = await consumer.AskStatement("2026-12-08");

        Assert.That(asked[^1], Is.EqualTo($"GET /v1/accounts/{Account}/statements/2026-12-08"));
        var statement = consumer.StatementOf("2026-12-08")!;
        Assert.That(stated.Statement, Is.SameAs(statement));
        Assert.That(stated.Body, Is.EqualTo(Encoding.UTF8.GetBytes(Eighth)));
        Assert.That(
            (statement.MessageId, statement.StatementId, statement.CreatedDateTime, statement.Account, statement.Currency),
            Is.EqualTo(("s8", "s8", "2026-12-23T03:14:15Z", Account, "NZD")));
        Assert.That(
            (statement.Opening, statement.Closing),
            Is.EqualTo((new ConsumerBalance("100.00", "NZD", "CRDT", "2026-12-08"), new ConsumerBalance("70.00", "NZD", "CRDT", "2026-12-08"))));
        Assert.That(statement.Entries.Select(entry => (entry.Entry, entry.Status, entry.IsReversal)), Is.EqualTo(new[]
        {
            (consumer.Entries[4], "BOOK", false), (consumer.Entries[5], "BOOK", true),
        }));
    }

    [Test]
    public async Task It_takes_the_statements_of_dates_that_follow_each_other_one_with_no_entry_among_them()
    {
        var consumer = await Holding(Feed, [], Xml(Fifth), Xml(Sixth), Xml(Seventh), Xml(Eighth));

        for (var day = 5; day <= 8; day++)
        {
            Assert.That((await consumer.AskStatement(Date(day))).Statement, Is.Not.Null, Date(day));
        }

        Assert.That(consumer.StatementOf("2026-12-07")!.Entries, Is.Empty);
    }

    [Test]
    public async Task It_takes_a_balance_below_zero_by_its_indicator()
    {
        var consumer = await Holding([InFeed("e1", "DBIT", "10.00", 5)], [], Xml(Statement(5, "s5", 0m, -10m, Ntry("e1", "DBIT", "10.00", 5))));

        Assert.That((await consumer.AskStatement("2026-12-05")).Statement!.Closing, Is.EqualTo(new ConsumerBalance("10.00", "NZD", "DBIT", "2026-12-05")));
    }

    [Test]
    public async Task After_an_error_or_a_failure_it_holds_no_statement_of_the_date()
    {
        var consumer = await Holding(
            Feed, [],
            Answer(HttpStatusCode.ServiceUnavailable, """{ "status": 503, "kind": "statementNotReady", "title": "Later.", "traceId": "t" }""", "application/problem+json"),
            Xml("<html><body>A page of no bank.</body></html>"),
            Xml(Sixth[..^20]),
            Xml(""),
            () => throw new HttpRequestException("no connection"));

        var got = new List<(HttpStatusCode?, string?)>();
        for (var n = 0; n < 5; n++)
        {
            var stated = await consumer.AskStatement("2026-12-06");
            got.Add((stated.Status, stated.Kind));
            Assert.That((stated.Statement, consumer.StatementOf("2026-12-06")), Is.EqualTo(((ConsumerStatement?)null, (ConsumerStatement?)null)));
        }

        Assert.That(got, Is.EqualTo(new (HttpStatusCode?, string?)[]
        {
            (HttpStatusCode.ServiceUnavailable, "statementNotReady"), (HttpStatusCode.OK, null), (HttpStatusCode.OK, null), (HttpStatusCode.OK, null), (null, null),
        }));
    }

    private static IEnumerable<TestCaseData> Refused()
    {
        yield return Case("an entry id that it does not hold", "e9", Statement(6, "s6", 100m, 100m, E2, E3.Replace("e3", "e9", StringComparison.Ordinal), E4));
        yield return Case("an amount that differs by one cent", "50.01", Statement(6, "s6", 100m, 100.01m, E2, E3.Replace("50.00", "50.01", StringComparison.Ordinal), E4));
        yield return Case("another value date", "e3", Statement(6, "s6", 100m, 100m, E2, E3.Replace("<ValDt><Dt>2026-12-06", "<ValDt><Dt>2026-12-05", StringComparison.Ordinal), E4));
        yield return Case("a payee as the payer", "e4", Sixth.Replace("Cdtr", "Dbtr", StringComparison.Ordinal));
        yield return Case("two entries in the other order", "e2", Statement(6, "s6", 100m, 100m, E3, E2, E4));
        yield return Case("the middle one of three entries left out", "e4", Statement(6, "s6", 100m, 50m, E2, E4));
        yield return Case("an entry booked the day after its date", "2026-12-08", Statement(7, "s7", 100m, 120m, E5));
        yield return Case("a closing balance that is off by one cent from its entries", "100.01", Statement(6, "s6", 100m, 100.01m, E2, E3, E4));
        yield return Case("a closing balance that is not the feed's there", "101.00", Statement(6, "s6", 101m, 101m, E2, E3, E4));
        yield return Case("a reversal indicator on an entry with a return reason", "e5", Statement(8, "s8", 100m, 70m, E5.Replace("<Sts>", "<RvslInd>true</RvslInd><Sts>", StringComparison.Ordinal), E6));
        yield return Case("a reversal indicator on an entry that returns nothing", "e1", Statement(5, "s5", 0m, 100m, E1.Replace("<Sts>", "<RvslInd>true</RvslInd><Sts>", StringComparison.Ordinal)));
        yield return Case("no reversal indicator on an entry the bank took back", "e6", Statement(8, "s8", 100m, 70m, E5, E6.Replace("<RvslInd>true</RvslInd>", "", StringComparison.Ordinal)));
        yield return Case("a statement in USD for a feed in NZD", "USD", Seventh.Replace("NZD", "USD", StringComparison.Ordinal));
        yield return Case("a statement with no closing balance", "CLBD", Seventh.Replace("CLBD", "ITBD", StringComparison.Ordinal));

        static TestCaseData Case(string name, string word, string document) =>
            new TestCaseData(Regex.Match(document, "<Dt>(2026-[0-9-]+)</Dt>").Groups[1].Value, word, document).SetName($"It refuses {name}");
    }

    [TestCaseSource(nameof(Refused))]
    public async Task It_refuses_a_statement_that_breaks_a_rule_and_holds_nothing_of_it(string date, string word, string document)
    {
        var consumer = await Holding(Feed, [], Xml(document));

        Assert.That(() => consumer.AskStatement(date), Throws.TypeOf<StatementRefusedException>().With.Message.Contains(word).And.Message.Contains(Account).And.Message.Contains(date));
        Assert.That(consumer.StatementOf(date), Is.Null);
    }

    private static IEnumerable<TestCaseData> RefusedAfterTheDateBefore()
    {
        yield return Case("an opening balance that is not the closing balance of the date before", "125.00", Feed, Sixth, Statement(7, "s7", 125m, 125m));
        yield return Case("the statement id of another date", "s6", Feed, Sixth, Statement(7, "s6", 100m, 100m));

        // What is left out adds up to nothing, so no balance tells.
        yield return Case(
            "a first entry that is not the one after the last of the date before", "e4",
            [InFeed("e1", "CRDT", "100.00", 6), InFeed("e2", "CRDT", "10.00", 7), InFeed("e3", "DBIT", "10.00", 7, """, "returnOf": "e2" """), InFeed("e4", "CRDT", "5.00", 7)],
            Statement(6, "s6", 0m, 100m, Ntry("e1", "CRDT", "100.00", 6)),
            Statement(7, "s7", 100m, 105m, Ntry("e4", "CRDT", "5.00", 7)));

        static TestCaseData Case(string name, string word, string[] feed, string sixth, string seventh) =>
            new TestCaseData(word, feed, sixth, seventh).SetName($"It refuses {name}");
    }

    [TestCaseSource(nameof(RefusedAfterTheDateBefore))]
    public async Task It_refuses_a_statement_that_does_not_follow_the_date_before(string word, string[] feed, string sixth, string seventh)
    {
        var consumer = await Holding(feed, [], Xml(sixth), Xml(seventh));
        Assert.That((await consumer.AskStatement("2026-12-06")).Statement, Is.Not.Null);

        Assert.That(() => consumer.AskStatement("2026-12-07"), Throws.TypeOf<StatementRefusedException>().With.Message.Contains(word).And.Message.Contains("2026-12-07"));
    }

    [Test]
    public async Task The_first_entry_after_a_date_with_no_entry_is_the_one_after_the_last_date_that_had_one()
    {
        var consumer = await Holding(
            [InFeed("e1", "CRDT", "100.00", 6), InFeed("e2", "CRDT", "10.00", 8), InFeed("e3", "DBIT", "10.00", 8, """, "returnOf": "e2" """), InFeed("e4", "CRDT", "5.00", 8)],
            [],
            Xml(Statement(6, "s6", 0m, 100m, Ntry("e1", "CRDT", "100.00", 6))), Xml(Seventh), Xml(Statement(8, "s8", 100m, 105m, Ntry("e4", "CRDT", "5.00", 8))));
        await consumer.AskStatement("2026-12-06");
        await consumer.AskStatement("2026-12-07");

        Assert.That(() => consumer.AskStatement("2026-12-08"), Throws.TypeOf<StatementRefusedException>().With.Message.Contains("e4"));
    }

    [Test]
    public async Task A_statement_id_that_is_held_for_another_account_is_refused()
    {
        var ids = new RunIds();
        const string other = "99-0001-0000003-000";
        var first = new ReferenceConsumer(Bank([], Page(), Xml(Statement(7, "s7", 0m, 0m))), other, "secret", ids);
        await first.Pull();
        await first.AskStatement("2026-12-07");
        var consumer = new ReferenceConsumer(Bank([], Page(), Xml(Statement(7, "s7", 0m, 0m))), Account, "secret", ids);
        await consumer.Pull();

        Assert.That(() => consumer.AskStatement("2026-12-07"), Throws.TypeOf<StatementRefusedException>().With.Message.Contains(other));
    }

    [Test]
    public async Task It_takes_an_element_that_it_does_not_know()
    {
        var more = Sixth
            .Replace("<Acct>", "<ElctrncSeqNb>7</ElctrncSeqNb><Acct>", StringComparison.Ordinal)
            .Replace("<Sts>", "<Note Any=\"thing\"><More/></Note><Sts>", StringComparison.Ordinal);
        var consumer = await Holding(Feed, [], Xml(more));

        Assert.That((await consumer.AskStatement("2026-12-06")).Statement!.Entries, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task Asked_again_the_same_document_passes_and_so_does_one_with_other_white_space()
    {
        var consumer = await Holding(Feed, [], Xml(Sixth), Xml(Sixth), Xml(BetweenElements().Replace(Sixth, ">\n    <")));
        var first = (await consumer.AskStatement("2026-12-06")).Statement;

        for (var n = 0; n < 2; n++)
        {
            Assert.That((await consumer.AskStatement("2026-12-06")).Statement, Is.Not.Null);
            Assert.That(consumer.StatementOf("2026-12-06"), Is.SameAs(first));
        }
    }

    private static IEnumerable<TestCaseData> OtherAnswers()
    {
        yield return new TestCaseData("<MsgId>s6", "<MsgId>s9").SetName("Asked again, it refuses another message id");
        yield return new TestCaseData("<Id>s6", "<Id>s9").SetName("Asked again, it refuses another statement id");
        yield return new TestCaseData("03:14:15Z", "03:14:16Z").SetName("Asked again, it refuses another moment of making");
        yield return new TestCaseData("<Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy=\"NZD\">100.00", "<Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy=\"NZD\">100.01").SetName("Asked again, it refuses another balance");
        yield return new TestCaseData("Order 88", "Order 89").SetName("Asked again, it refuses another entry");
        yield return new TestCaseData(E4, "").SetName("Asked again, it refuses one entry less");
    }

    [TestCaseSource(nameof(OtherAnswers))]
    public async Task Asked_again_another_statement_is_refused_and_the_first_is_still_held(string old, string changed)
    {
        var other = Sixth.Replace(old, changed, StringComparison.Ordinal);
        Assert.That(other, Is.Not.EqualTo(Sixth), "nothing was changed");
        var consumer = await Holding(Feed, [], Xml(Sixth), Xml(other));
        var first = (await consumer.AskStatement("2026-12-06")).Statement;

        Assert.That(() => consumer.AskStatement("2026-12-06"), Throws.TypeOf<StatementRefusedException>().With.Message.Contains("2026-12-06"));
        Assert.That(consumer.StatementOf("2026-12-06"), Is.SameAs(first));
    }

    /// <summary>A consumer that only reads, and that has pulled the feed: its first entry in one page, and the others in a second.</summary>
    private static async Task<ReferenceConsumer> Holding(string[] feed, List<string> asked, params Func<HttpResponseMessage>[] answers)
    {
        var consumer = new ReferenceConsumer(Bank(asked, [Page(feed[..1]), Page(feed, from: 1), .. answers]), Account, "secret", new RunIds(), onlyReads: true);
        await consumer.Pull();
        await consumer.Pull();
        return consumer;
    }

    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> Bank(List<string> asked, params Func<HttpResponseMessage>[] answers)
    {
        var next = 0;
        return request =>
        {
            asked.Add($"{request.Method} {request.RequestUri!.OriginalString}");
            return Task.FromResult(answers[next++]());
        };
    }

    private static string Date(int day) => $"2026-12-{day:D2}";

    private static string InFeed(string id, string direction, string amount, int booked, string more = "") =>
        $$"""
        { "entryId": "{{id}}", "direction": "{{direction}}", "amount": { "amount": "{{amount}}", "currency": "NZD" },
          "bookingDate": "{{Date(booked)}}", "valueDate": "{{Date(booked)}}", "kind": "ordinary"{{more}} }
        """;

    /// <summary>The page of the feed's entries from one on, with the balance after the last of them.</summary>
    private static Func<HttpResponseMessage> Page(string[]? feed = null, int from = 0)
    {
        feed ??= [];
        var balance = feed.Sum(entry => decimal.Parse(Regex.Match(entry, "\"amount\": \"([0-9.]+)\"").Groups[1].Value, CultureInfo.InvariantCulture) * (entry.Contains("CRDT", StringComparison.Ordinal) ? 1 : -1));
        return Answer(
            HttpStatusCode.OK,
            $$"""
            { "entries": [ {{string.Join(", ", feed[from..])}} ], "cursor": "c{{feed.Length}}", "hasMore": false,
              "statementBalance": { "amount": "{{balance.ToString("0.00", CultureInfo.InvariantCulture)}}", "currency": "NZD" } }
            """,
            "application/json");
    }

    private static string Statement(int day, string id, decimal opening, decimal closing, params string[] entries) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Document xmlns=\"urn:iso:std:iso:20022:tech:xsd:camt.053.001.08\"><BkToCstmrStmt>"
        + $"<GrpHdr><MsgId>{id}</MsgId><CreDtTm>2026-12-23T03:14:15Z</CreDtTm></GrpHdr>"
        + $"<Stmt><Id>{id}</Id><Acct><Id><Othr><Id>{Account}</Id></Othr></Id><Ccy>NZD</Ccy></Acct>"
        + Bal("OPBD", opening, day) + Bal("CLBD", closing, day) + string.Concat(entries)
        + "</Stmt></BkToCstmrStmt></Document>";

    private static string Bal(string code, decimal balance, int day) =>
        $"<Bal><Tp><CdOrPrtry><Cd>{code}</Cd></CdOrPrtry></Tp><Amt Ccy=\"NZD\">{Math.Abs(balance).ToString("0.00", CultureInfo.InvariantCulture)}</Amt>"
        + $"<CdtDbtInd>{(balance < 0 ? "DBIT" : "CRDT")}</CdtDbtInd><Dt><Dt>{Date(day)}</Dt></Dt></Bal>";

    private static string Ntry(string id, string direction, string amount, int booked, string details = "", bool reversal = false) =>
        $"<Ntry><Amt Ccy=\"NZD\">{amount}</Amt><CdtDbtInd>{direction}</CdtDbtInd>{(reversal ? "<RvslInd>true</RvslInd>" : "")}<Sts><Cd>BOOK</Cd></Sts>"
        + $"<BookgDt><Dt>{Date(booked)}</Dt></BookgDt><ValDt><Dt>{Date(booked)}</Dt></ValDt><AcctSvcrRef>{id}</AcctSvcrRef><BkTxCd><Prtry><Cd>ordinary</Cd></Prtry></BkTxCd>"
        + (details.Length == 0 ? "" : $"<NtryDtls><TxDtls>{details}</TxDtls></NtryDtls>") + "</Ntry>";

    private static Func<HttpResponseMessage> Xml(string document) => Answer(HttpStatusCode.OK, document, "application/xml");

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body, string mediaType) =>
        () => new HttpResponseMessage(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) { Headers = { ContentType = new(mediaType) } } };

    [GeneratedRegex("><")]
    private static partial Regex BetweenElements();
}
