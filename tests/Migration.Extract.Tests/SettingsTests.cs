using MyBank.Migration.Extract.Tests.Support;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG4 R6: the four variables of <c>extract</c>, with the forms of CH9 R2.</summary>
public sealed class SettingsTests : ExtractFixture
{
    [TestCase(BaseUrl)]
    [TestCase(Tenant)]
    [TestCase(User)]
    [TestCase(Password)]
    public async Task A_variable_that_is_missing_is_named(string variable)
    {
        Variables.Remove(variable);

        await IsWrong(variable);
    }

    [TestCase(BaseUrl, "")]
    [TestCase(BaseUrl, "127.0.0.1:14480/fineract-provider/api/v1")]
    [TestCase(BaseUrl, "ftp://127.0.0.1/fineract-provider/api/v1")]
    [TestCase(BaseUrl, "http://127.0.0.1:14480/fineract-provider/api/v1?tenant=default")]
    [TestCase(BaseUrl, "http://mifos:hidden-1@127.0.0.1:14480/fineract-provider/api/v1")]
    [TestCase(Tenant, "the default")]
    [TestCase(User, "mi:fos")]
    [TestCase(Password, "p@ss\u0007-9Zq")]
    [TestCase(Password, "")]
    public async Task A_value_outside_its_form_is_named_by_its_variable_and_not_repeated(string variable, string value)
    {
        Variables[variable] = value;

        await IsWrong(variable);
        if (value.Length > 0)
        {
            Assert.That(Error.ToString(), Does.Not.Contain(value));
        }
    }

    [Test]
    public async Task Two_problems_are_both_named()
    {
        Variables.Remove(Tenant);
        Variables[Password] = "p@ss\n-9Zq";

        await IsWrong(Tenant, Password);
    }

    private async Task IsWrong(params string[] variables)
    {
        var exit = await Extract();

        Assert.That(exit, Is.EqualTo(2));
        string[] all = [BaseUrl, Tenant, User, Password];
        Assert.That(all.Where(variable => Error.ToString().Contains(variable, StringComparison.Ordinal)), Is.EquivalentTo(variables));
        AssertNothingWasDone();
    }
}
