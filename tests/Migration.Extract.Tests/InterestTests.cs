using MyBank.FineractStandIn;
using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R14: the figure of interest of every active account is as at the date, or the extract is refused.</summary>
public sealed class InterestTests : ExtractFixture
{
    [Test]
    public async Task An_active_account_that_held_money_has_the_date_and_one_that_never_did_has_none_and_a_figure_of_zero()
    {
        Fill();

        await IsMade();

        Assert.That(Interest(SmallBank.Used), Is.EqualTo("""{"interestNotPosted":"0.400000","lastInterestCalculationDate":"2026-12-05"}"""));
        Assert.That(Interest(SmallBank.Blocked), Is.EqualTo("""{"interestNotPosted":"0.850000","lastInterestCalculationDate":"2026-12-05"}"""));
        Assert.That(Interest(SmallBank.Unused), Is.EqualTo("""{"interestNotPosted":"0","lastInterestCalculationDate":null}"""));
    }

    [Test]
    public async Task An_account_in_any_other_state_is_taken_as_it_is()
    {
        Fill();

        await IsMade();

        Assert.That(Interest(SmallBank.PaidOut), Is.EqualTo("""{"interestNotPosted":"4.430000","lastInterestCalculationDate":"2026-11-20"}"""));
        Assert.That(Interest(SmallBank.Applied), Is.EqualTo("""{"interestNotPosted":"0","lastInterestCalculationDate":null}"""));
    }

    [Test]
    public async Task Each_active_account_whose_figure_is_as_at_another_date_is_named_with_that_date()
    {
        var bank = Fill();
        bank[SmallBank.Used].ShowsInterest(0.40m, new DateOnly(2026, 12, 1));
        bank[SmallBank.Blocked].ShowsInterest(0.85m, new DateOnly(2026, 12, 4));

        await IsRefused($"the account {SmallBank.Used}: as at 2026-12-01", $"the account {SmallBank.Blocked}: as at 2026-12-04", "in the advance that closes 2026-12-05", "cannot be worked out afterwards");
    }

    [Test]
    public async Task An_active_account_with_a_figure_and_no_date_is_named()
    {
        Fill()[SmallBank.Unused].ShowsInterest(0.01m, null);

        await IsRefused($"the account {SmallBank.Unused}: with no date");
    }

    private string Interest(string number)
    {
        var line = Lines("accounts.jsonl").Single(line => line.StartsWith($"{{\"externalId\":\"{number}\"", StringComparison.Ordinal));
        return $"{{{line[line.IndexOf("\"interestNotPosted\"", StringComparison.Ordinal)..line.IndexOf(",\"interestPostedTillDate\"", StringComparison.Ordinal)]}}}";
    }
}
