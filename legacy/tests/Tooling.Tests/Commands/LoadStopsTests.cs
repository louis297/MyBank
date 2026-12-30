namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R15 to R17: a load that stops, a load that goes on from where another stopped, and a second load.</summary>
public sealed class LoadStopsTests : LoadFixture
{
    [Test]
    public async Task A_second_load_sends_only_the_reads_and_writes_that_nothing_was_changed()
    {
        Fineract = FakeFineract.Loaded(Network);

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Fineract.Requests, Is.EqualTo(LoadedReads));
        Assert.That(OutputLines, Is.EqualTo(new[] { "Nothing was changed." }));
    }

    [Test]
    public async Task Partly_loaded_the_load_creates_the_rest_and_takes_the_ids_it_read()
    {
        Fineract = FakeFineract.Loaded(Network);
        foreach (var code in Chart.Skip(10).Select(row => row.Code))
        {
            Fineract.GlAccounts.Remove(Fineract.GlAccount(code));
        }

        Fineract.TaxComponents.Clear();
        Fineract.TaxGroups.Clear();
        Fineract.ProductList.Clear();
        Fineract.IdentifierTypes.Remove(Fineract.IdentifierType("IRD number"));

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Fineract.Requests, Is.EqualTo(ImageReads.Concat(AllWrites.Skip(2 + 10))));
        var writes = Fineract.Writes;
        Assert.That(writes.Take(6).Select(write => (string?)Body(write)!["glCode"]), Is.EqualTo(Chart.Skip(10).Select(row => row.Code)));
        Assert.That(Body(writes[6])!["creditAccountId"]!.GetValue<long>(), Is.EqualTo(4), "the id read for 2030-NZD");
        Assert.That(Body(writes[7])!["creditAccountId"]!.GetValue<long>(), Is.EqualTo(102), "the id the answer gave 2030-USD");
        Assert.That(OutputLines, Has.Length.EqualTo(15));
    }

    /// <summary>MG6 R6: a bank of before MG6 lacks the type alone, and the load adds it.</summary>
    [Test]
    public async Task With_the_type_IRD_number_alone_missing_the_load_creates_it_and_names_it()
    {
        Fineract = FakeFineract.Loaded(Network);
        Fineract.IdentifierTypes.Remove(Fineract.IdentifierType("IRD number"));

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        Assert.That(Fineract.Requests, Is.EqualTo(LoadedReads.Append("POST /codes/1/codevalues")));
        Assert.That(OutputLines, Has.Length.EqualTo(1));
        Assert.That(OutputLines[0], Does.Contain("IRD number"));
    }

    [Test]
    public async Task A_refusal_of_the_fifth_GL_account_stops_the_load_and_names_it_and_the_error_code()
    {
        Fineract.Write = (_, number) => number == 2 + 5
            ? FakeFineract.Refusal(403, "error.msg.glAccount.unknown.data.integrity.issue")
            : null;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("2900-NZD").And.Contain("error.msg.glAccount.unknown.data.integrity.issue"));
        Assert.That(Fineract.Requests, Is.EqualTo(ImageReads.Concat(AllWrites.Take(2 + 5))));
        Assert.That(Body(Fineract.Writes[^1])!["glCode"]!.GetValue<string>(), Is.EqualTo("2900-NZD"));
    }

    [Test]
    public async Task A_failure_of_the_first_tax_group_stops_the_load_and_names_it()
    {
        Fineract.Write = (_, number) => number == 2 + 16 + 2 + 1 ? FakeFineract.NoResponse() : null;

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("Withholding tax (NZD)"));
        Assert.That(Fineract.Requests, Is.EqualTo(ImageReads.Concat(AllWrites.Take(2 + 16 + 2 + 1))));
        Assert.That(Fineract.Writes.Select(write => write.Body), Is.Unique);
    }

    [Test]
    public async Task After_a_lost_answer_the_next_load_finds_what_was_made_and_does_not_make_it_again()
    {
        Fineract.Write = (_, number) => number == 2 + 16 + 1 ? FakeFineract.NoResponse() : null;
        var first = await Load();
        Assert.That(first, Is.EqualTo(Command.Failed));
        var sentBefore = Network.Sent.Count;

        // Fineract made the component whose answer was lost.
        Fineract = FakeFineract.Loaded(Network);
        Fineract.TaxComponents.Remove(Fineract.TaxComponent("Withholding tax 17.5% (USD)"));
        Fineract.TaxGroups.Clear();
        Fineract.ProductList.Clear();
        var second = await Load();

        Assert.That(second, Is.EqualTo(Command.Done), Error.ToString());
        var components = Network.Sent.Skip(sentBefore).Where(sent => sent.Method == "POST" && FakeFineract.Below(sent) == "/taxes/component").ToArray();
        Assert.That(components.Select(sent => (string?)Body(sent)!["name"]), Is.EqualTo(new[] { "Withholding tax 17.5% (USD)" }));
    }
}
