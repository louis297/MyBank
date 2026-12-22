using System.Text.Json.Nodes;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R15 to R19: what a journal entry becomes, from the canned responses.</summary>
public sealed class JournalItemTests
{
    private const string InterestAndTax = "baseline/journalentries_savingsId=8_glAccountId=3_offset=3_limit=200_transactionDetails=true";
    private const string Corporate = "baseline/journalentries_savingsId=1_glAccountId=3_offset=0_limit=4_transactionDetails=true";

    private static readonly BusinessDate November1 = BusinessDate.Of(2026, 11, 1);
    private static readonly BusinessDate December1 = BusinessDate.Of(2026, 12, 1);
    private static readonly BusinessDate December6 = BusinessDate.Of(2026, 12, 6);

    [Test]
    public void A_deposit_is_an_ordinary_credit_and_a_withdrawal_an_ordinary_debit()
    {
        var items = Items(Corporate);

        Assert.That(items[0], Is.EqualTo(Movement.Of(Ref("S1"), Direction.Credit, Nzd(250000.00m), November1, November1, MovementKind.Ordinary)));
        Assert.That(items[1], Is.EqualTo(Movement.Of(Ref("S2"), Direction.Debit, Nzd(37671.15m), November1, November1, MovementKind.Ordinary)));
    }

    [Test]
    public void An_interest_posting_is_a_credit_of_the_kind_interest_and_its_tax_a_debit_of_the_kind_tax() =>
        Assert.That(Items(InterestAndTax), Is.EqualTo(new ActivityItem[]
        {
            Movement.Of(Ref("S1279"), Direction.Credit, Nzd(22.86m), December1, December1, MovementKind.Interest),
            Movement.Of(Ref("S1278"), Direction.Debit, Nzd(4.00m), December1, December1, MovementKind.Tax),
        }));

    [Test]
    public void The_undo_of_a_deposit_is_an_undoing_with_the_entrys_own_reference_and_the_date_of_the_deposit()
    {
        var items = Items(Checks(219));

        Assert.That(items, Has.Count.EqualTo(5));
        Assert.That(items[1], Is.EqualTo(Movement.Of(Ref("S1884"), Direction.Credit, Nzd(200m), December6, BusinessDate.Of(2026, 11, 2), MovementKind.Ordinary)));
        Assert.That(items[4], Is.EqualTo(Undoing.Of(Ref("J3337"), Ref("S1884"), December6, BusinessDate.Of(2026, 11, 2))));
    }

    [Test]
    public void The_undo_of_a_withdrawal_is_an_undoing_of_that_withdrawal() =>
        Assert.That(Items(Checks(220))[4], Is.EqualTo(Undoing.Of(Ref("J3348"), Ref("S1890"), December6, BusinessDate.Of(2026, 11, 21))));

    [Test]
    public void A_posting_made_anew_is_the_undoings_of_the_old_ones_and_two_new_movements() =>
        Assert.That(Items(Checks(196)).Skip(3), Is.EqualTo(new ActivityItem[]
        {
            Movement.Of(Ref("S1766"), Direction.Credit, Nzd(38.00m), December6, December1, MovementKind.Interest),
            Movement.Of(Ref("S1765"), Direction.Debit, Nzd(6.65m), December6, December1, MovementKind.Tax),
            Movement.Of(Ref("S1767"), Direction.Credit, Nzd(100m), December6, BusinessDate.Of(2026, 12, 3), MovementKind.Ordinary),
            Undoing.Of(Ref("J3145"), Ref("S1763"), December6, BusinessDate.Of(2026, 11, 11)),
            Undoing.Of(Ref("J3147"), Ref("S1766"), December6, December1),
            Undoing.Of(Ref("J3150"), Ref("S1765"), December6, December1),
            Movement.Of(Ref("S1769"), Direction.Credit, Nzd(28.00m), December6, December1, MovementKind.Interest),
            Movement.Of(Ref("S1768"), Direction.Debit, Nzd(4.90m), December6, December1, MovementKind.Tax),
        }));

    [Test]
    public void A_back_dated_deposit_has_the_business_date_as_its_booking_date_and_its_own_date_as_its_value_date() =>
        Assert.That(
            Items(Checks(198)).SingleOrDefault(item => item?.Source == Ref("S1786")),
            Is.EqualTo(Movement.Of(Ref("S1786"), Direction.Credit, Nzd(3000m), December6, BusinessDate.Of(2026, 11, 5), MovementKind.Ordinary)));

    [Test]
    public void No_two_items_of_a_journal_have_one_source_reference()
    {
        foreach (var savings in new[] { 196, 198, 219, 220 })
        {
            Assert.That(Items(Checks(savings)).Select(item => item?.Source), Is.Unique, $"{savings}");
        }
    }

    [Test]
    public void An_entry_of_zero_is_no_item()
    {
        var items = Items(Checks(178));

        Assert.That(items.Take(4), Is.All.TypeOf<Movement>());
        Assert.That(items.Skip(4), Is.EqualTo(new ActivityItem?[] { null, null }));
    }

    [TestCase("1050.000000", "JPY", 1050)]
    [TestCase("1.234000", "KWD", 1.234)]
    public void An_amount_is_in_the_minor_unit_of_its_currency(string amount, string currency, decimal expected)
    {
        var item = Item(entry =>
        {
            entry["amount"] = JsonNode.Parse(amount);
            entry["currency"]!["code"] = currency;
        });

        Assert.That(item, Is.TypeOf<Movement>());
        Assert.That(((Movement)item!).Amount, Is.EqualTo(Money.Of(expected, Currency.FromCode(currency))));
    }

    private static readonly (string What, string Named, Action<JsonNode> Change)[] Wrong =
    [
        ("no details", "transactionDetails", entry => entry.AsObject().Remove("transactionDetails")),
        ("another type", "savingsAccountTransactionType.feeDeduction", entry => entry["transactionDetails"]!["transactionType"]!["code"] = "savingsAccountTransactionType.feeDeduction"),
        ("no type", "type", entry => entry["transactionDetails"]!.AsObject().Remove("transactionType")),
        ("another side", "SIDEWAYS", entry => entry["entryType"]!["value"] = "SIDEWAYS"),
        ("no side", "side", entry => entry.AsObject().Remove("entryType")),
        ("a transactionId of a loan", "transactionId", entry => entry["transactionId"] = "L12"),
        ("a transactionId of 19 digits", "transactionId", entry => entry["transactionId"] = "S1234567890123456789"),
        ("a transactionId with no digits", "transactionId", entry => entry["transactionId"] = "S"),
        ("another transactionId in the details", "transactionId", entry => { entry["transactionId"] = "S7"; entry["transactionDetails"]!["transactionId"] = 8; }),
        ("too many decimal places", "amount", entry => entry["amount"] = JsonNode.Parse("10.005000")),
        ("an amount below zero", "amount", entry => entry["amount"] = JsonNode.Parse("-1.000000")),
        ("an amount that is a string", "amount", entry => entry["amount"] = "10.00"),
        ("no amount", "amount", entry => entry.AsObject().Remove("amount")),
        ("another currency", "currency", entry => entry["currency"]!["code"] = "XXX"),
        ("no currency", "currency", entry => entry.AsObject().Remove("currency")),
        ("no transactionDate", "transactionDate", entry => entry["transactionDate"] = JsonNode.Parse("[2026,2,30]")),
        ("no submittedOnDate", "submittedOnDate", entry => entry.AsObject().Remove("submittedOnDate")),
    ];

    private static IEnumerable<string> WrongOnes => Wrong.Select(wrong => wrong.What);

    [TestCaseSource(nameof(WrongOnes))]
    public void An_entry_with(string what)
    {
        var (_, named, change) = Wrong.Single(wrong => wrong.What == what);

        var item = Item(change);

        Assert.That(item, Is.TypeOf<UnreadableItem>());
        Assert.That(item!.Source, Is.EqualTo(Ref("J2")), "the reference of the entry");
        Assert.That(((UnreadableItem)item).Reason, Does.Contain(named));
    }

    [Test]
    public void A_wrong_entry_that_is_zero_too_is_still_unreadable()
    {
        var item = Item(entry =>
        {
            entry["amount"] = JsonNode.Parse("0.000000");
            entry["entryType"]!["value"] = "SIDEWAYS";
        });

        Assert.That(item, Is.TypeOf<UnreadableItem>());
        Assert.That(item!.Source, Is.EqualTo(Ref("J2")));
    }

    private static string Checks(int savings) => $"checks/journalentries_savingsId={savings}_glAccountId=3_offset=0_limit=200_transactionDetails=true";

    private static SourceReference Ref(string id) => SourceReference.Of("fineract", id);

    private static Money Nzd(decimal amount) => Money.Of(amount, Currency.FromCode("NZD"));

    /// <summary>What each entry of a canned journal becomes.</summary>
    private static List<ActivityItem?> Items(string canned) => [.. Canned.Node(canned)["pageItems"]!.AsArray().Select(entry => Become(entry!))];

    /// <summary>What the first entry of the canned journal becomes, the deposit S1 of entry 2, with a change made to it.</summary>
    private static ActivityItem? Item(Action<JsonNode> change)
    {
        var entry = Canned.Node(Corporate)["pageItems"]!.AsArray()[0]!;
        change(entry);
        return Become(entry);
    }

    private static ActivityItem? Become(JsonNode entry) => JournalItem.Of(entry["id"]!.GetValue<long>(), Canned.Element(entry.ToJsonString()));
}
