namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3 R22, R23: what <c>book</c> refuses before it books. Each refusal exits with 1, says why, and sends nothing
/// that is not a GET.
/// </summary>
public sealed class BookRefusedTests : BookFixture
{
    private async Task Refused(params string[] named)
    {
        var exit = await Book();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        foreach (var text in named)
        {
            Assert.That(Error.ToString(), Does.Contain(text));
        }

        Assert.That(WriteRequests, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
    }

    [Test]
    public async Task A_Fineract_with_no_business_date_is_refused()
    {
        Bank.BusinessDate = null;

        await Refused("no business date");
    }

    [Test]
    public async Task A_business_date_before_the_first_is_refused()
    {
        Bank.BusinessDate = new DateOnly(2026, 10, 31);

        await Refused("2026-10-31", "2026-11-01");
    }

    [Test]
    public async Task A_missing_product_is_refused_and_load_comes_first()
    {
        Bank.Products.Remove("CUSD");

        await Refused("CUSD", "load");
    }

    [Test]
    public async Task A_missing_payment_type_is_refused()
    {
        Bank.PaymentTypes.Clear();
        Bank.PaymentTypes["Cash"] = 3;

        await Refused("Money Transfer");
    }

    /// <summary>MG6 R22.</summary>
    [Test]
    public async Task A_Fineract_without_the_type_IRD_number_is_refused_and_load_comes_first()
    {
        Bank.IdentifierTypes.Remove("IRD number");

        await Refused("IRD number", "load");
    }

    [Test]
    public async Task A_business_date_left_out_is_named()
    {
        Bank.Holds(PlansTo(First));
        Bank.BusinessDate = First.AddDays(2);

        await Refused("2026-11-02");
    }

    [Test]
    public async Task A_business_date_before_whose_last_step_is_missing_is_named()
    {
        var first = PlanOf(First);
        Bank.Holds(first, first.Steps.Count - 1);
        Bank.BusinessDate = First.AddDays(1);

        await Refused("2026-11-01");
    }

    [Test]
    public void The_step_looked_for_is_the_last_of_the_latest_plan_before_that_has_one()
    {
        var first = PlanOf(First);
        var second = PlanOf(First.AddDays(1));
        var empty = new Plan(First.AddDays(2), []);

        Assert.That(Booking.LastStepBefore([first, second, empty]), Is.EqualTo((second.Date, second.Steps[^1])));
        Assert.That(Booking.LastStepBefore([first, empty]), Is.EqualTo((first.Date, first.Steps[^1])));
        Assert.That(Booking.LastStepBefore([empty]), Is.Null);
        Assert.That(Booking.LastStepBefore([]), Is.Null);
    }
}
