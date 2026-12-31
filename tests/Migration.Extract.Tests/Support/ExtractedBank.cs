using MyBank.FineractStandIn;

namespace MyBank.Migration.Extract.Tests.Support;

/// <summary>An extract that the verb <c>extract</c> makes of a stand-in, for the one test of each later verb that reads one (MG2 R39; MG9 R26).</summary>
internal static class ExtractedBank
{
    public static async Task Write(StandIn bank, string folder)
    {
        var variables = new Dictionary<string, string?>
        {
            [ExtractFixture.BaseUrl] = bank.BaseAddress.AbsoluteUri,
            [ExtractFixture.Tenant] = bank.Tenant,
            [ExtractFixture.User] = bank.User,
            [ExtractFixture.Password] = bank.Password,
        };
        await using var error = new StringWriter();
        var made = await LegacySideVerb.All.Single(verb => verb.Name == "extract").Run([folder], variables.GetValueOrDefault, TextWriter.Null, error, TimeProvider.System);
        Assert.That(made, Is.Zero, error.ToString());
    }
}
