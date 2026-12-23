using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Intake;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH10 R34: a text that is no date is refused before anything is read.</summary>
public class BusinessDateConfirmingFormTests
{
    [TestCase("2027-1-1")]
    [TestCase("2027-02-30")]
    [TestCase("")]
    [TestCase("2027-01-01 ")]
    public async Task A_text_that_is_no_date_is_refused_before_anything_is_read(string text)
    {
        // The store is on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        var confirming = new BusinessDateConfirming(Contexts(nowhere), new FakeTimeProvider(Now), NullLogger<BusinessDateConfirming>.Instance);

        Assert.That(await confirming.Confirm(text, "local", CancellationToken.None), Is.EqualTo(new ConfirmBusinessDateOutcome.NotADate()));
    }
}
