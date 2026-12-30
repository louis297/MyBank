using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R13: a Fineract in which a piece is different is refused, and nothing is written to it.</summary>
public sealed class LoadDifferentTests : LoadFixture
{
    [SetUp]
    public void FromTheLoadedBank() => Fineract = FakeFineract.Loaded(Network);

    [Test]
    public async Task A_GL_account_with_another_name_is_reported_and_nothing_is_written()
    {
        Fineract.GlAccount("2010-NZD")["name"] = "Deposits by hand (NZD)";

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2010-NZD").And.Contain("name")
            .And.Contain("Customer deposits (NZD)").And.Contain("Deposits by hand (NZD)"));
        Assert.That(Fineract.Writes, Is.Empty);
        Assert.That(Fineract.Requests, Is.EqualTo(LoadedReads));
    }

    [Test]
    public async Task From_the_image_with_maker_checker_on_nothing_is_written_though_almost_every_piece_is_missing()
    {
        Fineract = FakeFineract.Image(Network);
        Fineract.Setting("maker-checker")["enabled"] = true;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("maker-checker").And.Contain("enabled"));
        Assert.That(Fineract.Writes, Is.Empty);
        Assert.That(Output.ToString(), Is.Empty);
    }

    [Test]
    public async Task Two_differences_are_both_reported()
    {
        Fineract.Product("SUSD")["nominalAnnualInterestRate"] = JsonNode.Parse("2.0");
        Fineract.TaxComponent("Withholding tax 17.5% (NZD)")["percentage"] = 15;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        var error = Error.ToString();
        Assert.That(error, Does.Contain("SUSD").And.Contain("nominalAnnualInterestRate").And.Contain("1.825").And.Contain("2.0"));
        Assert.That(error, Does.Contain("Withholding tax 17.5% (NZD)").And.Contain("percentage").And.Contain("17.5").And.Contain("15"));
        Assert.That(Fineract.Writes, Is.Empty);
    }

    [Test]
    public async Task With_one_GL_account_missing_and_one_product_different_nothing_is_written()
    {
        Fineract.GlAccounts.Remove(Fineract.GlAccount("5900-USD"));
        Fineract.Product("CNZD")["allowOverdraft"] = true;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("CNZD").And.Contain("allowOverdraft"));
        Assert.That(Fineract.Writes, Is.Empty);
    }

    /// <summary>MG6 R6.</summary>
    [Test]
    public async Task A_type_IRD_number_that_is_not_active_is_reported_and_nothing_is_written()
    {
        Fineract.IdentifierType("IRD number")["active"] = false;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("IRD number").And.Contain("active"));
        Assert.That(Fineract.Writes, Is.Empty);
    }

    [Test]
    public async Task The_refusal_says_the_way_on()
    {
        Fineract.GlAccount("2010-NZD")["disabled"] = true;

        await Load();

        Assert.That(Error.ToString(), Does.Contain("remove").And.Contain("start").And.Contain("load"));
    }
}
