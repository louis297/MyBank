namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG5 R12, R13: the balances, the amounts on hold, and the interest earned and not yet posted.</summary>
public sealed class ReportBalancesTests : ReportFixture
{
    private static readonly DateOnly Eighth = new(2026, 11, 8);

    /// <summary>The balance of each planned account: its deposits less its withdrawals, with the test's interest less its tax.</summary>
    private Dictionary<string, (string Currency, decimal Balance)> PlannedBalances()
    {
        var balances = PlannedAccounts.ToDictionary(held => held.Account.Number.ToString(), held => (Currency: held.Account.Currency.Code, Balance: 0m));
        foreach (var (_, step) in Steps.Where(held => held.Step.Kind is StepKind.Deposit or StepKind.Withdrawal))
        {
            var number = step.Account!.Number.ToString();
            var amount = FakeBank.Decimal(step.Amount!);
            balances[number] = (balances[number].Currency, balances[number].Balance + (step.Kind == StepKind.Deposit ? amount : -amount));
        }

        foreach (var (account, interest, tax) in TestInterest)
        {
            balances[account.ExternalId] = (balances[account.ExternalId].Currency, balances[account.ExternalId].Balance + interest - tax);
        }

        return balances;
    }

    /// <summary>The amount each planned account has on hold: its holds that no release names.</summary>
    private static Dictionary<string, decimal> PlannedHolds()
    {
        var released = Steps.Where(held => held.Step.Kind == StepKind.Release).Select(held => held.Step.HoldReference).ToHashSet();
        return Steps.Where(held => held.Step.Kind == StepKind.Hold && !released.Contains(held.Step.Reference))
            .GroupBy(held => held.Step.Account!.Number.ToString())
            .ToDictionary(account => account.Key, account => account.Sum(held => FakeBank.Decimal(held.Step.Amount!)));
    }

    private IEnumerable<FakeBank.Account> InNzd => Bank.Accounts.Values.Where(account => CurrencyOf(account) == "NZD").OrderBy(account => account.Id);

    [Test]
    public async Task The_balances_lines_give_the_number_of_accounts_and_the_sum_of_the_planned_balances_for_each_currency()
    {
        await Report();

        var balances = PlannedBalances().Values.ToList();
        Assert.That(LinesOf("balances"), Is.EqualTo(new[]
        {
            $"balances NZD {balances.Count(held => held.Currency == "NZD")} {Amount(balances.Where(held => held.Currency == "NZD").Sum(held => held.Balance))}",
            $"balances USD {balances.Count(held => held.Currency == "USD")} {Amount(balances.Where(held => held.Currency == "USD").Sum(held => held.Balance))}",
        }), Error.ToString());
    }

    [Test]
    public async Task The_on_hold_lines_give_the_number_of_accounts_with_a_hold_in_place_and_the_sum_of_those_holds()
    {
        await Report();

        var holds = PlannedHolds();
        Assert.That(holds, Is.Not.Empty);
        var currencies = PlannedAccounts.ToDictionary(held => held.Account.Number.ToString(), held => held.Account.Currency.Code);
        string Line(string currency)
        {
            var inCurrency = holds.Where(hold => currencies[hold.Key] == currency).ToList();
            return $"on-hold {currency} {inCurrency.Count} {Amount(inCurrency.Sum(hold => hold.Value))}";
        }

        Assert.That(LinesOf("on-hold"), Is.EqualTo(new[] { Line("NZD"), Line("USD") }), Error.ToString());
    }

    [Test]
    public async Task An_account_that_never_held_money_adds_one_to_the_count_and_nothing_to_the_amount()
    {
        await Report();
        var before = LinesOf("balances").ToList();
        Output.GetStringBuilder().Clear();
        var customer = Bank.AddCustomer(new FakeBank.Customer { ExternalId = "TEST-EMPTY", LegalForm = 1, FirstName = "Ana", LastName = "Kahu", ActivationDate = First });
        Bank.AddAccount(new FakeBank.Account
        {
            ExternalId = "TEST-EMPTY-ACCOUNT", ClientId = customer.Id, ProductId = Bank.Products["SUSD"], Status = 300, SubmittedOn = First, ApprovedOn = First, ActivatedOn = First,
        });

        await Report();

        var usd = before.Single(line => line.StartsWith("balances USD ", StringComparison.Ordinal)).Split(' ');
        Assert.That(LinesOf("balances"), Is.EqualTo(new[]
        {
            before.Single(line => line.StartsWith("balances NZD ", StringComparison.Ordinal)),
            $"balances USD {int.Parse(usd[2], System.Globalization.CultureInfo.InvariantCulture) + 1} {usd[3]}",
        }), Error.ToString());
    }

    [Test]
    public async Task The_interest_lines_give_the_sum_and_for_each_date_the_accounts_whose_figure_is_as_at_it()
    {
        var three = InNzd.Take(3).ToList();
        (three[0].InterestNotPosted, three[0].InterestAsAt) = (0.80m, Eighth);
        (three[1].InterestNotPosted, three[1].InterestAsAt) = (1.40m, Tenth);
        (three[2].InterestNotPosted, three[2].InterestAsAt) = (0.25m, Tenth);

        await Report();

        Assert.That(LinesOf("interest-not-posted"), Is.EqualTo(new[] { "interest-not-posted NZD 2.45", "interest-not-posted USD 0.00" }), Error.ToString());
        var usd = Bank.Accounts.Values.Count(account => CurrencyOf(account) == "USD");
        Assert.That(LinesOf("interest-as-at"), Is.EqualTo(new[]
        {
            "interest-as-at NZD 2026-11-08 1 0.80",
            "interest-as-at NZD 2026-11-10 2 1.65",
            $"interest-as-at NZD none {InNzd.Count() - 3} 0.00",
            $"interest-as-at USD none {usd} 0.00",
        }));
    }

    [Test]
    public async Task The_report_asks_Fineract_to_work_out_no_interest_and_its_figure_is_what_the_stand_in_holds_whatever_the_balances()
    {
        var account = InNzd.First();
        (account.InterestNotPosted, account.InterestAsAt) = (123.45m, Tenth);
        account.BalanceShift = 0m;

        await Report();

        Assert.That(LinesOf("interest-not-posted"), Has.Member("interest-not-posted NZD 123.45"), Error.ToString());
        Assert.That(Bank.Requests, Has.None.Contains("calculateInterest").And.None.Contains("postInterest").And.None.Contains("command="));
    }
}
