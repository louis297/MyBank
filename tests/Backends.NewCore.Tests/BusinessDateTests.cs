using MyBank.Backends.NewCore.Tests.Support;
using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R20: the business date of the new core on the port.</summary>
public sealed class BusinessDateTests : AdapterFixture
{
    [Test]
    public async Task It_is_that_of_the_core_also_while_it_is_closing_and_the_next_one_once_it_has_closed()
    {
        await InFastForward();
        Assert.That(await Backend.CurrentBusinessDate(CancellationToken.None), Is.EqualTo(new BusinessDateAnswer.Found(Day(1))));

        await StartAlone();
        Assert.That(await Backend.CurrentBusinessDate(CancellationToken.None), Is.EqualTo(new BusinessDateAnswer.Found(Day(1))));

        await OnDay(2);
        Assert.That(await Backend.CurrentBusinessDate(CancellationToken.None), Is.EqualTo(new BusinessDateAnswer.Found(Day(2))));
    }

    [Test]
    public async Task A_core_with_no_business_date_is_unreachable_and_the_reason_says_so()
    {
        await Empty();

        Assert.That(
            await Backend.CurrentBusinessDate(CancellationToken.None),
            Is.EqualTo(new BusinessDateAnswer.Unreachable("The new core has no business date")));
    }

    /// <summary>The ledger reads the date through EF Core, which gives a server's refusal as the cause of an exception of its own.</summary>
    [Test]
    public async Task A_store_that_failed_is_unreachable_with_the_type_of_the_exception_of_the_database()
    {
        await OnTheSharedDatabase();

        Assert.That(
            await WithNoStore.CurrentBusinessDate(CancellationToken.None),
            Is.EqualTo(new BusinessDateAnswer.Unreachable("The store of the new core failed: SqlException")));
        Assert.That(ErrorLines, Is.Empty);
    }
}
