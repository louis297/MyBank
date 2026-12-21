using MyBank.Backends.Port.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R24 and R25: the canned backend gives the business date a test set, or unreachable.</summary>
public class CannedBackendTests
{
    [Test]
    public async Task The_canned_backend_gives_the_business_date_the_test_set()
    {
        var backend = new CannedBackend { BusinessDate = BusinessDate.Of(2026, 12, 21) };

        var answer = await backend.CurrentBusinessDate(CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new BusinessDateAnswer.Found(BusinessDate.Of(2026, 12, 21))));
    }

    [Test]
    public async Task The_canned_backend_gives_unreachable_when_the_test_says_so()
    {
        var backend = new CannedBackend { BusinessDate = BusinessDate.Of(2026, 12, 21), BusinessDateUnreachable = "no answer in time" };

        var answer = await backend.CurrentBusinessDate(CancellationToken.None);

        Assert.That(answer, Is.EqualTo(new BusinessDateAnswer.Unreachable("no answer in time")));
    }

    [Test]
    public async Task The_canned_backend_gives_its_activity_in_pages_with_the_balance_on_the_last()
    {
        var backend = new CannedBackend();
        backend.Account("99-0001-0000045-000").Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m).PageSize = 2;
        var account = AccountNumber.Of("99-0001-0000045-000");

        var first = (ActivityAnswer.Found)await backend.ActivityAfter(account, null, CancellationToken.None);
        var second = (ActivityAnswer.Found)await backend.ActivityAfter(account, first.Page.Position, CancellationToken.None);

        Assert.That(first.Page.Items, Has.Count.EqualTo(2));
        Assert.That(first.Page.IsLast, Is.False);
        Assert.That(second.Page.Items, Has.Count.EqualTo(1));
        Assert.That(second.Page.IsLast, Is.True);
        Assert.That(second.Page.Balance, Is.EqualTo(Money.Of(75.50m, Currency.FromCode("NZD"))));
    }
}
