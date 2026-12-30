using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R11, R14, R19: loading an empty Fineract, and the verb <c>load</c>.</summary>
public sealed class LoadTests : LoadFixture
{
    [Test]
    public async Task From_the_image_the_27_writes_come_after_the_reads_in_the_order_of_R14()
    {
        await Load();

        Assert.That(Fineract.Requests, Is.EqualTo(ImageReads.Concat(AllWrites)));
        Assert.That(Fineract.Writes, Has.Count.EqualTo(27));
    }

    [Test]
    public async Task Each_body_is_the_one_of_the_spec_with_the_ids_the_answers_gave()
    {
        await Load();

        var writes = Fineract.Writes;
        Assert.That(writes, Has.Count.EqualTo(27));
        Assert.That(Body(writes[0]), Is.EqualTo(JsonNode.Parse("""{"enabled":true}""")).Using<JsonNode>(JsonNode.DeepEquals));
        Assert.That(Body(writes[1]), Is.EqualTo(JsonNode.Parse("""{"currencies":["NZD","USD"]}""")).Using<JsonNode>(JsonNode.DeepEquals));

        // The canned answers give the ids from 101 on, one for each create, in the order the creates are sent.
        var chart = Chart.ToArray();
        for (var index = 0; index < chart.Length; index++)
        {
            var (code, name, type) = chart[index];
            Assert.That(Body(writes[2 + index]), Is.EqualTo(GlAccountBody(code, name, type)).Using<JsonNode>(JsonNode.DeepEquals), code);
        }

        long[] nzd = [101, 102, 103, 104, 105, 106, 107, 108];
        long[] usd = [109, 110, 111, 112, 113, 114, 115, 116];
        JsonNode[] expected =
        [
            TaxComponentBody("NZD", 104),
            TaxComponentBody("USD", 112),
            TaxGroupBody("NZD", 117),
            TaxGroupBody("USD", 118),
            ProductBody("SNZD", "Savings account (NZD)", "NZD", "3.65", nzd, 119),
            ProductBody("SUSD", "Savings account (USD)", "USD", "1.825", usd, 120),
            ProductBody("CNZD", "Corporate account (NZD)", "NZD", "0", nzd, null),
            ProductBody("CUSD", "Corporate account (USD)", "USD", "0", usd, null),
            JsonNode.Parse("""{"name":"IRD number","position":5,"isActive":true}""")!,
        ];
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.That(Body(writes[18 + index]), Is.EqualTo(expected[index]).Using<JsonNode>(JsonNode.DeepEquals), writes[18 + index].Body);
        }

        Assert.That(writes.Select(write => write.ContentType), Has.All.EqualTo("application/json"));
    }

    [Test]
    public async Task No_request_sets_a_business_date_and_none_goes_to_a_read_route_with_another_method()
    {
        await Load();

        Assert.That(Fineract.Writes, Is.Not.Empty);
        Assert.That(Fineract.Requests, Has.None.Contains("/businessdate"));
        var allowed = new[] { "PUT /configurations/name/enable-business-date", "PUT /currencies", "POST /glaccounts", "POST /taxes/component", "POST /taxes/group", "POST /savingsproducts", "POST /codes/1/codevalues" };
        Assert.That(Fineract.Requests.Where(request => !request.StartsWith("GET ", StringComparison.Ordinal)).Distinct(), Is.SubsetOf(allowed));
    }

    [Test]
    public async Task The_command_exits_with_0_and_writes_27_lines_each_naming_its_piece_by_its_key()
    {
        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Done), Error.ToString());
        string[] keys =
        [
            "enable-business-date", "currencies",
            .. Chart.Select(row => row.Code),
            "Withholding tax 17.5% (NZD)", "Withholding tax 17.5% (USD)", "Withholding tax (NZD)", "Withholding tax (USD)",
            "SNZD", "SUSD", "CNZD", "CUSD", "IRD number",
        ];
        Assert.That(OutputLines, Has.Length.EqualTo(27));
        for (var index = 0; index < keys.Length; index++)
        {
            Assert.That(OutputLines[index], Does.Contain(keys[index]));
        }
    }

    [TestCase(new string[0], "verb")]
    [TestCase(new[] { "load", "extra" }, "extra")]
    public async Task Wrong_arguments_exit_with_2_and_the_usage_names_load(string[] arguments, string named)
    {
        var exit = await Run(arguments);

        Assert.That(exit, Is.EqualTo(Command.Wrong));
        Assert.That(Error.ToString(), Does.Contain(named).And.Contain("load"));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_cannot_be_reached_load_exits_with_1_and_names_start()
    {
        Network.Respond = (_, _) => throw new HttpRequestException("Connection refused.");

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
    }

    [Test]
    public async Task With_no_password_store_load_exits_with_1_names_start_and_makes_no_store()
    {
        File.Delete(StorePath);

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
        Assert.That(File.Exists(StorePath), Is.False);
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task With_a_store_that_has_no_api_password_load_exits_with_1_names_start_and_changes_no_store()
    {
        File.WriteAllText(StorePath, """{"database":"Kf7-qLm2Xc9RtYb4Wn8ZpA3s"}""");
        var before = File.ReadAllText(StorePath);

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Error.ToString(), Does.Contain("start"));
        Assert.That(File.ReadAllText(StorePath), Is.EqualTo(before));
        Assert.That(Network.Sent, Is.Empty);
    }

    [Test]
    public async Task When_Fineract_answers_401_load_exits_with_1()
    {
        Network.Always(401, "other-shape-401");

        var exit = await Load();

        Assert.That(exit, Is.EqualTo(Command.Failed));
        Assert.That(Network.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Every_request_carries_the_stores_api_password()
    {
        await Load();

        var expected = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("mifos:" + Store.Find(PasswordName.Api)));
        Assert.That(Network.Sent, Is.Not.Empty);
        Assert.That(Network.Sent.Select(sent => sent.Headers.Authorization?.ToString()), Has.All.EqualTo(expected));
    }
}
