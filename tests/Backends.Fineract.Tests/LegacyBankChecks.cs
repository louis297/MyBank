using System.Text.Json;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;
using MyBank.TestSupport.Fineract;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>
/// CH9 R36 to R38: the adapter against a real Fineract that is the baseline, and quiet. Each check compares what the
/// adapter gives with what Fineract says by another path. Each is skipped without the two variables of R36.
/// </summary>
public sealed class LegacyBankChecks
{
    private static readonly string[] EntryMembers =
    [
        "id", "glAccountId", "entityId", "transactionId", "entryType.value", "amount", "currency.code", "transactionDate", "submittedOnDate",
    ];

    private static readonly string[] DetailMembers = ["transactionDetails.transactionId", "transactionDetails.transactionType.code"];

    private readonly List<string> _warnings = [];

    private static IEnumerable<TestCaseData> CorporateAccounts =>
        LegacyBank.CorporateAccounts.Select(account => new TestCaseData(account.Number, account.Currency));

    private static IEnumerable<string> EveryAccount => LegacyBank.CorporateAccounts.Select(account => account.Number).Append("99-0001-0000037-000");

    [Test]
    public async Task The_business_date_is_the_one_Fineract_gives()
    {
        using var bank = LegacyBank.Open();
        using var backend = Backend(bank);

        var answer = await backend.CurrentBusinessDate(CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new BusinessDateAnswer.Found(BusinessDate.FromDateOnly(await bank.BusinessDate()))));
    }

    [TestCaseSource(nameof(CorporateAccounts))]
    public async Task A_corporate_account_agrees_with_Fineracts_search_and_with_its_balance(string number, string currency)
    {
        using var bank = LegacyBank.Open();
        using var backend = Backend(bank);

        var pages = await Pages(backend, number);
        var transactions = await bank.Transactions(number);

        var items = pages.SelectMany(page => page.Items).ToList();
        Assert.That(items, Is.All.InstanceOf<Movement>());
        var movements = items.Cast<Movement>().ToList();
        Assert.That(movements, Is.Not.Empty);
        Assert.That(
            movements.OrderBy(movement => long.Parse(movement.Source.Id[1..], System.Globalization.CultureInfo.InvariantCulture)).Select(Text),
            Is.EqualTo(transactions
                .Where(transaction => transaction is { Type: "deposit" or "withdrawal", Reversed: false })
                .Select(transaction => $"fineract:S{transaction.Id} {(transaction.Type == "deposit" ? "Credit" : "Debit")} "
                    + $"{Money.Of(transaction.Amount, Currency.FromCode(currency)).ToLogText()} booked {transaction.SubmittedOn:yyyy-MM-dd} value {transaction.Date:yyyy-MM-dd} Ordinary")));
        var sum = movements.Sum(movement => movement.Direction == Direction.Credit ? movement.Amount.Amount : -movement.Amount.Amount);
        var balance = pages[^1].Balance!;
        Assert.That(balance.Currency.Code, Is.EqualTo(currency));
        Assert.That(sum, Is.EqualTo(balance.Amount));
        Assert.That(balance.Amount, Is.EqualTo(await bank.Balance(number)));
        Assert.That(_warnings, Is.Empty);
    }

    [Test]
    public async Task The_interest_and_the_tax_of_the_first_ordinary_account_are_movements_of_their_kinds()
    {
        using var bank = LegacyBank.Open();
        using var backend = Backend(bank);

        var movements = (await Pages(backend, "99-0001-0000037-000")).SelectMany(page => page.Items).OfType<Movement>().ToList();

        var interest = movements.Single(movement => movement.Kind == MovementKind.Interest);
        var tax = movements.Single(movement => movement.Kind == MovementKind.Tax);
        Assert.That((interest.Direction, interest.Amount, interest.ValueDate), Is.EqualTo((Direction.Credit, Money.Of(5.29m, Currency.FromCode("NZD")), BusinessDate.Of(2026, 12, 1))));
        Assert.That((tax.Direction, tax.Amount), Is.EqualTo((Direction.Debit, Money.Of(0.93m, Currency.FromCode("NZD")))));
    }

    [TestCaseSource(nameof(EveryAccount))]
    public async Task Every_page_is_the_same_when_it_is_asked_for_again(string number)
    {
        using var bank = LegacyBank.Open();
        using var backend = Backend(bank);

        var first = await Pages(backend, number);
        var again = await Pages(backend, number);
        var after = await Page(backend, number, first[^1].Position);

        Assert.That(again.Select(page => page.Position), Is.EqualTo(first.Select(page => page.Position)));
        Assert.That(again.Select(page => page.Balance), Is.EqualTo(first.Select(page => page.Balance)));
        Assert.That(again.SelectMany(page => page.Items), Is.EqualTo(first.SelectMany(page => page.Items)));
        Assert.That(after.Items, Is.Empty);
        Assert.That(after.IsLast, Is.True);
        Assert.That(after.Position, Is.EqualTo(first[^1].Position));
        Assert.That(after.Balance, Is.EqualTo(first[^1].Balance));
    }

    [Test]
    public async Task A_number_no_account_has_is_an_unknown_account()
    {
        using var bank = LegacyBank.Open();
        using var backend = Backend(bank);

        var answer = await backend.ActivityAfter(AccountNumber.Of("99-0001-0099999-000"), null, CancellationToken.None);

        Assert.That(answer, Is.InstanceOf<ActivityAnswer.UnknownAccount>());
    }

    [TestCase("businessdate", 200, "[].type", "[].date")]
    [TestCase("businessdate_unknown-tenant.400", 400, "status", "error")]
    [TestCase("businessdate_wrong-password.401", 401, "status", "error")]
    [TestCase("savingsaccounts_external-id_99-0001-0000002-000", 200, "id", "savingsProductId", "currency.code", "summary.accountBalance")]
    [TestCase("savingsaccounts_external-id_99-0001-0000045-000", 200, "id", "savingsProductId", "currency.code", "summary.accountBalance")]
    [TestCase("savingsaccounts_external-id_99-0001-0099999-000.404", 404, "userMessageGlobalisationCode", "errors[].userMessageGlobalisationCode")]
    [TestCase("savingsproducts_3", 200, "accountingMappings.savingsControlAccount.id")]
    public async Task Fineract_answers_in_the_shape_of_the_canned_response(string canned, int status, params string[] members)
    {
        using var bank = LegacyBank.Open();
        var path = "/" + canned.Split('.')[0].Replace("_unknown-tenant", string.Empty, StringComparison.Ordinal).Replace("_wrong-password", string.Empty, StringComparison.Ordinal).Replace('_', '/');

        var (answered, body) = await bank.Send(path, status == 400 ? "nosuch" : LegacyBank.Tenant, status == 401 ? "not-the-password" : null);

        Assert.That(answered, Is.EqualTo(status));
        AssertShape(body, canned, members);
    }

    [TestCase("journalentries_savingsId=1_glAccountId=3_offset=0_limit=4_transactionDetails=true")]
    [TestCase("journalentries_savingsId=8_glAccountId=3_offset=0_limit=200_transactionDetails=true")]
    [TestCase("journalentries_savingsId=8_glAccountId=3_offset=3_limit=200_transactionDetails=true")]
    [TestCase("journalentries_savingsId=8_glAccountId=3_offset=4_limit=2")]
    [TestCase("journalentries_savingsId=8_glAccountId=3_offset=5_limit=200_transactionDetails=true")]
    public async Task Fineract_answers_in_the_shape_of_the_canned_journal(string canned)
    {
        using var bank = LegacyBank.Open();
        var details = canned.EndsWith("transactionDetails=true", StringComparison.Ordinal);

        var (answered, body) = await bank.Send("/journalentries?" + canned["journalentries_".Length..].Replace('_', '&') + "&orderBy=id&sortOrder=ASC");

        Assert.That(answered, Is.EqualTo(200));
        AssertShape(body, canned, ["pageItems", .. EntryMembers.Concat(details ? DetailMembers : []).Select(member => "pageItems[]." + member)]);
    }

    private FineractBackend Backend(LegacyBank bank) =>
        new(new FineractSettings(new Uri(bank.Address), LegacyBank.Tenant, LegacyBank.User, bank.Password), TimeProvider.System, _warnings.Add, _warnings.Add);

    private static string Text(Movement movement) =>
        $"{movement.Source} {movement.Direction} {movement.Amount.ToLogText()} booked {movement.BookingDate} value {movement.ValueDate} {movement.Kind}";

    /// <summary>Every page of an account, from no position to the last page.</summary>
    private static async Task<IReadOnlyList<ActivityPage>> Pages(FineractBackend backend, string number)
    {
        var pages = new List<ActivityPage>();
        do
        {
            pages.Add(await Page(backend, number, pages.Count == 0 ? null : pages[^1].Position));
        }
        while (!pages[^1].IsLast);

        return pages;
    }

    private static async Task<ActivityPage> Page(FineractBackend backend, string number, IntakePosition? after)
    {
        var answer = await backend.ActivityAfter(AccountNumber.Of(number), after, CancellationToken.None);
        Assert.That(answer, Is.InstanceOf<ActivityAnswer.Found>(), answer.ToString());
        return ((ActivityAnswer.Found)answer).Page;
    }

    /// <summary>Each member is there, wherever the canned response has it, and has the JSON type it has there.</summary>
    private static void AssertShape(JsonElement body, string canned, string[] members)
    {
        var expected = Canned.Element(Canned.Text("baseline/" + canned));
        foreach (var member in members)
        {
            Assert.That(Kinds(body, member).Distinct(), Is.EquivalentTo(Kinds(expected, member).Distinct()), member);
        }
    }

    /// <summary>The JSON type at a path: <c>a.b</c> goes into a member, and <c>a[]</c> into each element.</summary>
    private static IEnumerable<string> Kinds(JsonElement element, string path)
    {
        if (path.Length == 0)
        {
            return [element.ValueKind.ToString()];
        }

        if (path.StartsWith("[]", StringComparison.Ordinal))
        {
            return element.EnumerateArray().SelectMany(item => Kinds(item, path[2..].TrimStart('.')));
        }

        var end = path.IndexOfAny(['.', '[']);
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(end < 0 ? path : path[..end], out var member)
            ? Kinds(member, end < 0 ? string.Empty : path[end..].TrimStart('.'))
            : ["missing"];
    }
}
