namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R15 to R18: how interest and tax are rounded, and the balance interest is worked out on.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class RoundingBehaviourChecks : BehaviourChecks
{
    private static readonly DateOnly December1 = new(2026, 12, 1);

    /// <summary>
    /// R15's table of exact halves: the product, the balance, the date of the one deposit, and the interest posted. For
    /// the rows of <c>SNZD</c>, R16's tax as well: <c>none</c> is no transaction "Withhold Tax" at all.
    /// </summary>
    private static readonly object?[][] Halves =
    [
        ["SNZD", "2.00", "2026-11-06", "0.00", "none"],
        ["SNZD", "10.00", "2026-11-06", "0.02", "none"],
        ["SNZD", "30.00", "2026-11-06", "0.08", "0.01"],
        ["SNZD", "50.00", "2026-11-06", "0.12", "0.02"],
        ["SNZD", "250.00", "2026-11-06", "0.62", "0.11"],
        ["SNZD", "1002.00", "2026-11-06", "2.50", "0.44"],
        ["K5NZ", "36.50", "2026-11-30", "0.00", null],
        ["K5NZ", "109.50", "2026-11-30", "0.02", null],
        ["K5NZ", "182.50", "2026-11-30", "0.02", null],
        ["K5NZ", "255.50", "2026-11-30", "0.04", null],
        ["K5NZ", "36.50", "2026-11-28", "0.02", null],
        ["K5NZ", "109.50", "2026-11-28", "0.04", null],
        ["K5NZ", "182.50", "2026-11-28", "0.08", null],
        ["K5NZ", "255.50", "2026-11-28", "0.10", null],
        ["K5NZ", "328.50", "2026-11-28", "0.14", null],
        ["K5NZ", "401.50", "2026-11-28", "0.16", null],
        ["K5NZ", "7.30", "2026-11-06", "0.02", null],
        ["K5NZ", "21.90", "2026-11-06", "0.08", null],
        ["K5NZ", "36.50", "2026-11-06", "0.12", null],
        ["K5NZ", "51.10", "2026-11-06", "0.18", null],
        ["K5NZ", "65.70", "2026-11-06", "0.22", null],
    ];

    [TestCaseSource(nameof(Halves))]
    public async Task R15_R16_interest_at_an_exact_half_is_rounded_to_even_and_so_is_tax(string product, string balance, string deposited, string posted, string? tax)
    {
        if (product != "SNZD")
        {
            await CheckProduct(product);
        }

        var date = DateOnly.Parse(deposited, System.Globalization.CultureInfo.InvariantCulture);
        var account = await OpenAccount(product, date);
        await Deposit(account, decimal.Parse(balance, System.Globalization.CultureInfo.InvariantCulture), date);

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(Of(listed, "interestPosting", December1), Is.EqualTo(new[] { Amount(posted) }));
        if (tax is not null)
        {
            Assert.That(Of(listed, "withholdTax", December1), Is.EqualTo(tax == "none" ? Array.Empty<decimal>() : [Amount(tax)]));
        }
    }

    [TestCase("80.00", "0.20", "0.04")]
    [TestCase("400.00", "1.00", "0.18")]
    public async Task R16_the_halves_of_tax_LG2_saw_go_up_to_the_even_digit(string balance, string interest, string tax)
    {
        var date = new DateOnly(2026, 11, 6);
        var account = await OpenAccount("SNZD", date);
        await Deposit(account, Amount(balance), date);

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(Of(listed, "interestPosting", December1), Is.EqualTo(new[] { Amount(interest) }));
        Assert.That(Of(listed, "withholdTax", December1), Is.EqualTo(new[] { Amount(tax) }));
    }

    [Test]
    public async Task R17_in_multiples_of_changes_neither_a_deposit_nor_interest_nor_tax()
    {
        await CheckProduct("KMNZ");
        var account = await OpenAccount("KMNZ");
        var sent = new[] { 10_000.00m, 12.34m, 7.50m, 2.49m };
        foreach (var amount in sent)
        {
            await Deposit(account, amount, November1);
        }

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(listed.Where(tx => tx.Kind == "deposit").Select(tx => tx.Amount), Is.EqualTo(sent));
        Assert.That(Of(listed, "interestPosting", December1), Is.EqualTo(new[] { 30.07m }));
        Assert.That(Of(listed, "withholdTax", December1), Is.EqualTo(new[] { 5.26m }));
    }

    [Test]
    public async Task R18_interest_is_worked_out_on_a_balance_from_which_the_tax_withheld_was_never_taken_off()
    {
        var october1 = new DateOnly(2026, 10, 1);
        var account = await OpenAccount("SNZD", october1);
        await Deposit(account, 10_000.00m, october1);

        await PostInterest(account);

        var listed = await Listed(account);
        Assert.That(Of(listed, "interestPosting", November1), Is.EqualTo(new[] { 31.00m }));
        Assert.That(Of(listed, "withholdTax", November1), Is.EqualTo(new[] { 5.42m }));
        Assert.That(Of(listed, "interestPosting", December1), Is.EqualTo(new[] { 30.09m }));
        Assert.That(Of(listed, "withholdTax", December1), Is.EqualTo(new[] { 5.27m }));
        Assert.That(await Balance(account), Is.EqualTo(10_050.40m));
    }

    /// <summary>The amounts of the transactions of a kind and a date that are not reversed.</summary>
    private static decimal[] Of(IEnumerable<Tx> listed, string kind, DateOnly date) =>
        [.. listed.Where(tx => tx.Kind == kind && tx.Date == date && !tx.Reversed).Select(tx => tx.Amount)];

    private static decimal Amount(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
