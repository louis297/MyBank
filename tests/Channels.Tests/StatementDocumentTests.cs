using System.Text;
using System.Xml.Linq;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Statements;
using MyBank.Payments.Domain;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R3 to R6 and R27: writing a statement as a camt.053 document, with values. Every document is held to ISO's schema.</summary>
public class StatementDocumentTests
{
    private const string Id = "5d0c4e8a9b7f4c12a3e6d1f08b29c7a4";
    private const string Returned = "bb7d0cf1ee44aca0bcc0f739b77b935f";
    private static readonly XNamespace Camt = "urn:iso:std:iso:20022:tech:xsd:camt.053.001.08";
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Counterparty Kauri = new("Kauri Timber Limited", "02-0500-0987654-001");

    [Test]
    public void The_statement_of_a_date_with_two_entries_says_each_element_in_the_schemas_order()
    {
        var document = Written(100m, 120m, [
            Entry(2, Direction.Debit, 30m) with { EntryId = "e2", ValueDate = BusinessDate.Of(2026, 12, 3) },
            Entry(3, Direction.Credit, 50m) with { EntryId = "e3" },
        ]);

        Assert.That(Leaves(document.Root!), Is.EqualTo(new[]
        {
            $"BkToCstmrStmt/GrpHdr/MsgId={Id}",
            "BkToCstmrStmt/GrpHdr/CreDtTm=2026-12-23T03:14:15Z",
            $"BkToCstmrStmt/Stmt/Id={Id}",
            "BkToCstmrStmt/Stmt/Acct/Id/Othr/Id=99-0001-0000002-000",
            "BkToCstmrStmt/Stmt/Acct/Ccy=NZD",
            "BkToCstmrStmt/Stmt/Bal/Tp/CdOrPrtry/Cd=OPBD",
            "BkToCstmrStmt/Stmt/Bal/Amt=NZD 100.00",
            "BkToCstmrStmt/Stmt/Bal/CdtDbtInd=CRDT",
            "BkToCstmrStmt/Stmt/Bal/Dt/Dt=2026-12-06",
            "BkToCstmrStmt/Stmt/Bal/Tp/CdOrPrtry/Cd=CLBD",
            "BkToCstmrStmt/Stmt/Bal/Amt=NZD 120.00",
            "BkToCstmrStmt/Stmt/Bal/CdtDbtInd=CRDT",
            "BkToCstmrStmt/Stmt/Bal/Dt/Dt=2026-12-06",
            "BkToCstmrStmt/Stmt/Ntry/Amt=NZD 30.00",
            "BkToCstmrStmt/Stmt/Ntry/CdtDbtInd=DBIT",
            "BkToCstmrStmt/Stmt/Ntry/Sts/Cd=BOOK",
            "BkToCstmrStmt/Stmt/Ntry/BookgDt/Dt=2026-12-06",
            "BkToCstmrStmt/Stmt/Ntry/ValDt/Dt=2026-12-03",
            "BkToCstmrStmt/Stmt/Ntry/AcctSvcrRef=e2",
            "BkToCstmrStmt/Stmt/Ntry/BkTxCd/Prtry/Cd=ordinary",
            "BkToCstmrStmt/Stmt/Ntry/Amt=NZD 50.00",
            "BkToCstmrStmt/Stmt/Ntry/CdtDbtInd=CRDT",
            "BkToCstmrStmt/Stmt/Ntry/Sts/Cd=BOOK",
            "BkToCstmrStmt/Stmt/Ntry/BookgDt/Dt=2026-12-06",
            "BkToCstmrStmt/Stmt/Ntry/ValDt/Dt=2026-12-06",
            "BkToCstmrStmt/Stmt/Ntry/AcctSvcrRef=e3",
            "BkToCstmrStmt/Stmt/Ntry/BkTxCd/Prtry/Cd=ordinary",
        }));
    }

    [Test]
    public void The_statement_of_a_date_with_no_entry_has_its_two_balances_and_no_entry()
    {
        var statement = Written(120m, 120m, []).Descendants(Camt + "Stmt").Single();

        Assert.That(statement.Elements().Select(element => element.Name.LocalName), Is.EqualTo(new[] { "Id", "Acct", "Bal", "Bal" }));
    }

    [Test]
    public void A_balance_below_zero_has_no_sign_and_says_debit()
    {
        var balances = Written(20m, -10m, [Entry(1, Direction.Debit, 30m)]).Descendants(Camt + "Bal").Select(balance => Leaves(balance)[1..3]);

        Assert.That(balances, Is.EqualTo(new[] { new[] { "Amt=NZD 20.00", "CdtDbtInd=CRDT" }, ["Amt=NZD 10.00", "CdtDbtInd=DBIT"] }));
    }

    [Test]
    public void An_inward_payment_has_the_payer_and_the_reference_and_no_references() => AssertDetails(
        Entry(1, Direction.Credit, 5m) with { Counterparty = Kauri, Reference = "Invoice 2026-118" },
        "RltdPties/Dbtr/Pty/Nm=Kauri Timber Limited", "RltdPties/DbtrAcct/Id/Othr/Id=02-0500-0987654-001", "RmtInf/Ustrd=Invoice 2026-118");

    [Test]
    public void A_payment_has_its_end_to_end_id_and_the_payee() => AssertDetails(
        Entry(1, Direction.Debit, 5m) with { EndToEndId = "PAY-2026-0042", Counterparty = Kauri, Reference = "December timber" },
        "Refs/EndToEndId=PAY-2026-0042", "RltdPties/Cdtr/Pty/Nm=Kauri Timber Limited", "RltdPties/CdtrAcct/Id/Othr/Id=02-0500-0987654-001", "RmtInf/Ustrd=December timber");

    [Test]
    public void A_payment_that_came_back_says_what_it_returns_and_why_and_is_no_reversal() => AssertDetails(
        Entry(1, Direction.Credit, 5m) with { EndToEndId = "PAY-2026-0042", Counterparty = Kauri, ReturnOf = Returned, ReturnReason = "AC04" },
        "Refs/EndToEndId=PAY-2026-0042", "Refs/Prtry/Tp=returnOf", $"Refs/Prtry/Ref={Returned}",
        "RltdPties/Dbtr/Pty/Nm=Kauri Timber Limited", "RltdPties/DbtrAcct/Id/Othr/Id=02-0500-0987654-001", "RtrInf/Rsn/Cd=AC04");

    [Test]
    public void An_inward_payment_that_was_recalled_is_a_debit_with_what_it_returns_and_why() => AssertDetails(
        Entry(1, Direction.Debit, 5m) with { Counterparty = Kauri, ReturnOf = Returned, ReturnReason = "FOCR" },
        "Refs/Prtry/Tp=returnOf", $"Refs/Prtry/Ref={Returned}",
        "RltdPties/Cdtr/Pty/Nm=Kauri Timber Limited", "RltdPties/CdtrAcct/Id/Othr/Id=02-0500-0987654-001", "RtrInf/Rsn/Cd=FOCR");

    [Test]
    public void An_entry_made_from_an_undoing_is_a_reversal_and_says_of_what()
    {
        var entry = EntryOf(Entry(1, Direction.Debit, 5m) with { ReturnOf = Returned }, EntryOrigin.Undoing);

        Assert.That(Leaves(entry)[1..4], Is.EqualTo(new[] { "CdtDbtInd=DBIT", "RvslInd=true", "Sts/Cd=BOOK" }));
        Assert.That(Leaves(entry.Descendants(Camt + "TxDtls").Single()), Is.EqualTo(new[] { "Refs/Prtry/Tp=returnOf", $"Refs/Prtry/Ref={Returned}" }));
    }

    [TestCase(MovementKind.Interest, "interest")]
    [TestCase(MovementKind.Tax, "tax")]
    public void The_kind_of_an_entry_is_the_banks_own_code(MovementKind kind, string code)
    {
        var entry = EntryOf(Entry(1, Direction.Credit, 5m) with { Kind = kind });

        Assert.That(Leaves(entry), Has.Exactly(1).EqualTo($"BkTxCd/Prtry/Cd={code}").And.None.StartsWith("BkTxCd/Domn"));
        Assert.That(entry.Descendants(Camt + "NtryDtls"), Is.Empty);
    }

    [TestCase("a & b < c > d")]
    [TestCase("Te Whānau o Waipareira")]
    [TestCase("\u6771\u4EAC \u4E09\u83F1")]
    [TestCase("\U00020BB7 \U0001F33F")]
    [TestCase("'quoted' \"twice\"  two spaces")]
    public void A_text_is_read_back_from_the_document_as_it_was_given(string text)
    {
        var entry = EntryOf(Entry(1, Direction.Credit, 5m) with { Counterparty = new Counterparty(text, "1"), Reference = text });

        Assert.That((entry.Descendants(Camt + "Nm").Single().Value, entry.Descendants(Camt + "Ustrd").Single().Value), Is.EqualTo((text, text)));
    }

    /// <summary>
    /// Half of a surrogate pair, in the middle and at the end. They are made here and not in an attribute, which the
    /// compiler writes as UTF-8, with another character in place of the half.
    /// </summary>
    private static IEnumerable<TestCaseData> HalvesOfAPair() =>
    [
        new TestCaseData("half \uD83C of a pair").SetArgDisplayNames("the first half, in the middle"),
        new TestCaseData("half of a pair \uD83C").SetArgDisplayNames("the first half, at the end"),
        new TestCaseData("half of a pair \uDF3F").SetArgDisplayNames("the second half"),
    ];

    [TestCaseSource(nameof(HalvesOfAPair))]
    public void A_text_that_xml_cannot_hold_is_a_fault_and_never_a_document(string text) => Assert.That(
        () => StatementDocument.Write(Of(0m, 5m, [new StatedEntry(Entry(1, Direction.Credit, 5m) with { Reference = text }, EntryOrigin.Movement)])),
        Throws.ArgumentException);

    [Test]
    public void Yen_are_written_with_no_decimal_places()
    {
        var yen = Currency.FromCode("JPY");
        var entry = Entry(1, Direction.Credit, 1050m, yen);
        var day = new StatementDay(BusinessDate.Of(2026, 12, 6), Id, 0, 1, Money.Zero(yen), Money.Of(1050m, yen), DateTimeOffset.UnixEpoch);

        var document = Read(StatementDocument.Write(Statement.Of(AccountNumber.Of("99-0001-0000002-000"), day, [new StatedEntry(entry, EntryOrigin.Movement)])));

        Assert.That(document.Descendants(Camt + "Amt").Select(amount => Leaves(amount).Single()), Is.EqualTo(new[] { "=JPY 0", "=JPY 1050", "=JPY 1050" }));
        Assert.That(document.Descendants(Camt + "Acct").Single().Element(Camt + "Ccy")!.Value, Is.EqualTo("JPY"));
    }

    [Test]
    public void The_same_statement_gives_the_same_bytes_from_an_xml_declaration_on()
    {
        var statement = Of(100m, 120m, [new StatedEntry(Entry(1, Direction.Credit, 20m) with { Counterparty = Kauri }, EntryOrigin.Movement)]);

        var first = StatementDocument.Write(statement);

        Assert.That(StatementDocument.Write(statement), Is.EqualTo(first));
        Assert.That(Encoding.UTF8.GetString(first, 0, 38), Is.EqualTo("<?xml version=\"1.0\" encoding=\"utf-8\"?>"));
        Assert.That(first, Has.None.EqualTo((byte)'\r'));
    }

    [Test]
    public void The_document_has_no_comment_no_instruction_no_prefix_and_no_attribute_but_the_currency()
    {
        var document = Written(0m, 5m, [Entry(1, Direction.Credit, 5m) with { Counterparty = Kauri, ReturnOf = Returned, ReturnReason = "AC04" }]);

        Assert.That(document.DocumentType, Is.Null);
        Assert.That(document.DescendantNodes().Where(node => node is XComment or XProcessingInstruction), Is.Empty);
        Assert.That(document.Descendants().Select(element => element.GetPrefixOfNamespace(element.Name.Namespace)), Has.All.Null);
        var attributes = document.Descendants().SelectMany(element => element.Attributes()).Select(attribute => attribute.Name.ToString()).ToList();
        Assert.That(attributes, Is.EqualTo(new[] { "xmlns", "Ccy", "Ccy", "Ccy" }));
    }

    /// <summary>The details of the entry are exactly these elements, and it is no reversal.</summary>
    private static void AssertDetails(ServedEntry entry, params string[] details)
    {
        var written = EntryOf(entry);
        Assert.That(Leaves(written.Descendants(Camt + "TxDtls").Single()), Is.EqualTo(details));
        Assert.That(written.Element(Camt + "RvslInd"), Is.Null);
    }

    private static XElement EntryOf(ServedEntry entry, EntryOrigin madeFrom = EntryOrigin.Movement) =>
        Read(StatementDocument.Write(Of(0m, 0m, [new StatedEntry(entry, madeFrom)]))).Descendants(Camt + "Ntry").Single();

    private static XDocument Written(decimal opening, decimal closing, ServedEntry[] entries) =>
        Read(StatementDocument.Write(Of(opening, closing, [.. entries.Select(entry => new StatedEntry(entry, EntryOrigin.Movement))])));

    /// <summary>The document, once ISO's schema has nothing against it.</summary>
    private static XDocument Read(byte[] document)
    {
        Assert.That(Iso20022Schema.Faults("camt.053.001.08", document), Is.Empty);
        return XDocument.Load(new MemoryStream(document));
    }

    /// <summary>A statement of 2026-12-06, made at 03:14:15.900, with entries that follow each other.</summary>
    private static Statement Of(decimal opening, decimal closing, StatedEntry[] entries)
    {
        var after = entries.Length == 0 ? 3 : entries[0].Served.SequenceNumber - 1;
        var at = new DateTimeOffset(2026, 12, 23, 16, 14, 15, 900, TimeSpan.FromHours(13));
        return Statement.Of(
            AccountNumber.Of("99-0001-0000002-000"),
            new StatementDay(BusinessDate.Of(2026, 12, 6), Id, after, after + entries.Length, Money.Of(opening, Nzd), Money.Of(closing, Nzd), at),
            entries);
    }

    private static ServedEntry Entry(long number, Direction direction, decimal amount, Currency? currency = null) => new(
        number, $"e{number}", direction, Money.Of(amount, currency ?? Nzd), Money.Zero(currency ?? Nzd), BusinessDate.Of(2026, 12, 6), BusinessDate.Of(2026, 12, 6), MovementKind.Ordinary,
        EndToEndId: null, Counterparty: null, Reference: null, ReturnOf: null, ReturnReason: null);

    /// <summary>Every element below the given one that holds a text, as "path=text", in order, an amount with its currency.</summary>
    private static string[] Leaves(XElement below) => [.. below.DescendantsAndSelf().Where(element => !element.HasElements).Select(element =>
        string.Join('/', element.AncestorsAndSelf().TakeWhile(ancestor => ancestor != below).Reverse().Select(step => step.Name.LocalName))
        + "=" + (element.Attribute("Ccy") is { } currency ? $"{currency.Value} " : string.Empty) + element.Value)];
}
